using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 国内杯赛：参赛队数不固定（18 队或 20 队），低排名球队先打预选轮，凑足 16 强。
    /// 18 队：4 队打 2 场预选赛，14 队轮空；20 队：8 队打 4 场预选赛，12 队轮空。
    /// 预选轮到 8 强战平要重赛（客场一方的主场），半决赛和决赛直接加时/点球。
    /// </summary>
    public static class CupEngine
    {
        public static readonly string[] StageNames = { "", "预选轮", "16 强", "8 强", "半决赛", "决赛" };

        /// <summary>需要重赛的最后一个轮次：预选轮、16 强、8 强。</summary>
        public const int LastReplayStage = 3;

        public static void Build(World world, SaveGame save)
        {
            CupState cup = new CupState();
            cup.Active = true;
            cup.Name = CupName(save.LeagueId);
            List<Team> teams = world.TeamsByLeague[save.LeagueId].OrderByDescending(t => t.Strength).ToList();
            // 目标始终是 16 强。N 队时：预选参赛数 P=(N-16)*2，轮空数 B=N-P。
            // 18 队 = 4 队打 2 场预选 + 14 队轮空；20 队 = 8 队打 4 场 + 12 队轮空。
            int preliminaryCount = Math.Max(0, Math.Min(teams.Count, (teams.Count - 16) * 2));
            if (preliminaryCount % 2 != 0)
                throw new InvalidOperationException("杯赛预选队数必须为偶数：" + teams.Count);
            int byeCount = teams.Count - preliminaryCount;
            cup.TeamIds = teams.Select(t => t.Id).ToList();
            cup.ByeIds = teams.Take(byeCount).Select(t => t.Id).ToList();
            cup.UserAlive = cup.TeamIds.Contains(save.TeamId);
            cup.Stage = 1;
            cup.Finished = false;
            cup.Champion = "";
            cup.Replays = new List<Fixture>();

            List<Team> preliminary = teams.Skip(byeCount).ToList();
            Shuffle(preliminary, new Rng(HashCup("cup-draw:" + save.Season + ":" + save.LeagueId)));
            for (int i = 0; i + 1 < preliminary.Count; i += 2)
                cup.Fixtures.Add(NewTie(save, preliminary[i].Id, preliminary[i + 1].Id, 1));
            save.Cup = cup;
            if (cup.UserAlive)
                ClubEngine.AddMessage(save, "足协", "cup", cup.Name + " 抽签结果",
                    "预选轮对阵已公布。排名靠前的 " + byeCount + " 支球队轮空，直接进入 16 强。" +
                    (preliminaryCount > 0 ? "其余 " + preliminaryCount + " 队先踢 " + (preliminaryCount / 2) + " 场预选赛。" : "") +
                    "预选轮到 8 强战平会择日重赛。");
        }

        private static string CupName(string leagueId)
        {
            if (leagueId == "pl") return "足总杯";
            if (leagueId == "laliga") return "国王杯";
            if (leagueId == "seriea") return "意大利杯";
            if (leagueId == "bundesliga") return "德国杯";
            if (leagueId == "ligue1") return "法国杯";
            return "国内杯赛";
        }

        private static Fixture NewTie(SaveGame save, string home, string away, int stage)
        {
            Fixture fixture = new Fixture();
            fixture.HomeId = home;
            fixture.AwayId = away;
            fixture.Round = stage;
            DateTime earliest = SeasonCalendar.CupTieDate(save, stage);
            DateTime date = SeasonCalendar.EarliestAvailableDate(save, new string[] { home, away }, earliest, 3);
            if (date.Date > earliest.Date)
                fixture.Note = "赛程避让 · 顺延至" + SeasonCalendar.WeekdayLabel(date);
            fixture.Date = date.ToString("yyyy-MM-dd");
            fixture.Played = false;
            return fixture;
        }

        public static Fixture UserFixture(World world, SaveGame save)
        {
            if (save.Cup == null || !save.Cup.Active) return null;
            int guard = 0;
            while (!save.Cup.Finished && guard++ < 40)
            {
                Fixture user = PendingTieForUser(save);
                if (user != null) return user;

                List<Fixture> pending = new List<Fixture>();
                pending.AddRange(save.Cup.Fixtures.Where(f => !f.Played));
                pending.AddRange(save.Cup.Replays.Where(f => !f.Played));
                if (pending.Count == 0)
                {
                    if (!Advance(world, save)) break;
                }
                else
                {
                    foreach (Fixture tie in pending) SimulateTie(world, save, tie);
                }
                if (!save.Cup.UserAlive && !save.Cup.Finished) SimulateToEnd(world, save);
            }
            return null;
        }

        private static Fixture PendingTieForUser(SaveGame save)
        {
            CupState cup = save.Cup;
            Fixture tie = cup.Fixtures
                .Where(f => !f.Played && f.Involves(save.TeamId))
                .OrderBy(f => f.Round).FirstOrDefault();
            Fixture replay = cup.Replays
                .Where(f => !f.Played && f.Involves(save.TeamId))
                .OrderBy(f => f.Round).FirstOrDefault();
            if (tie == null) return replay;
            if (replay == null) return tie;
            return replay.Round <= tie.Round ? replay : tie;
        }

        public static void ApplyUserResult(World world, SaveGame save, Fixture fixture, MatchResultData result)
        {
            fixture.Played = true;
            fixture.HomeGoals = result.HomeGoals;
            fixture.AwayGoals = result.AwayGoals;
            ClubEngine.ApplyMatchLoad(save, world.Team(fixture.HomeId), result.HomeAppeared, result, fixture.HomeId, fixture.HomeId == save.TeamId, fixture.Date);
            ClubEngine.ApplyMatchLoad(save, world.Team(fixture.AwayId), result.AwayAppeared, result, fixture.AwayId, fixture.AwayId == save.TeamId, fixture.Date);
            bool needsReplay = NeedsReplay(fixture);
            // 半决赛/决赛和重赛要在新闻生成前完成加时、点球，平局新闻不能先写“各取一分”。
            string winner = null;
            if (!needsReplay) winner = WinnerId(world, save, fixture);
            Newsroom.BuildMatchFeed(world, save, fixture, result, "国内杯赛");

            Fixture ownReplay = null;
            if (needsReplay)
            {
                ownReplay = EnsureReplay(save, fixture);
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                ClubEngine.AddMessage(save, "足协", "cup", "杯赛需要重赛",
                    StageNames[fixture.Round] + " " + (home != null ? home.Short : fixture.HomeId) + " " +
                    fixture.HomeGoals + "-" + fixture.AwayGoals + " " + (away != null ? away.Short : fixture.AwayId) +
                    " 战平，按赛制将在客场一方的主场重赛。");
            }
            else
            {
                if (winner == null) winner = WinnerId(world, save, fixture);
                if (winner != save.TeamId)
                {
                    save.Cup.UserAlive = false;
                    ClubEngine.AddMessage(save, "足协", "cup", "杯赛出局",
                        "球队在" + StageNames[fixture.Round] + "被淘汰，国内杯赛征程结束。");
                }
            }

            foreach (Fixture other in save.Cup.Fixtures.Where(f => f.Round == fixture.Round && !f.Played).ToList())
                SimulateTie(world, save, other);
            foreach (Fixture other in save.Cup.Replays.Where(f => f.Round == fixture.Round && !f.Played && f != fixture && f != ownReplay).ToList())
                SimulateTie(world, save, other);

            Advance(world, save);
            if (!save.Cup.UserAlive && !save.Cup.Finished) SimulateToEnd(world, save);

            string stage = fixture.Round >= 0 && fixture.Round < StageNames.Length ? StageNames[fixture.Round] : "杯赛";
            if (fixture.Replay) stage += "重赛";
            string outcome = needsReplay ? "D" : (winner == save.TeamId ? "W" : "L");
            ClubEngine.ProcessUserMatch(world, save, fixture, result, "国内杯赛", stage, outcome);
        }

        /// <summary>这一场打完是否还需要重赛。</summary>
        public static bool NeedsReplay(Fixture tie)
        {
            return tie != null && !tie.Replay && tie.Round <= LastReplayStage && tie.Played
                && tie.HomeGoals == tie.AwayGoals;
        }

        public static Fixture ReplayFor(SaveGame save, Fixture tie)
        {
            if (save == null || save.Cup == null || tie == null || save.Cup.Replays == null) return null;
            int index = save.Cup.Fixtures.IndexOf(tie);
            if (index < 0) return null;
            return save.Cup.Replays.FirstOrDefault(r => r.ReplayOf == index);
        }

        public static Fixture EnsureReplay(SaveGame save, Fixture tie)
        {
            if (save == null || save.Cup == null || tie == null || tie.Replay) return null;
            Fixture existing = ReplayFor(save, tie);
            if (existing != null) return existing;
            int index = save.Cup.Fixtures.IndexOf(tie);
            if (index < 0) return null;

            DateTime earliest = SeasonCalendar.CupTieDate(save, tie.Round).AddDays(7);
            DateTime parsed;
            if (!string.IsNullOrEmpty(tie.Date) && DateTime.TryParse(tie.Date, out parsed)) earliest = parsed.AddDays(7);
            DateTime date = SeasonCalendar.EarliestAvailableDate(save, new string[] { tie.AwayId, tie.HomeId }, earliest, 3);
            bool shifted = date.Date > earliest.Date;

            Fixture replay = new Fixture();
            replay.HomeId = tie.AwayId;
            replay.AwayId = tie.HomeId;
            replay.Round = tie.Round;
            replay.Replay = true;
            replay.ReplayOf = index;
            replay.Played = false;
            replay.Date = date.ToString("yyyy-MM-dd");
            replay.Note = shifted ? "重赛 · 为欧冠让路顺延到周三" : "重赛";
            save.Cup.Replays.Add(replay);
            return replay;
        }

        public static void SimulateTie(World world, SaveGame save, Fixture tie)
        {
            if (tie == null || tie.Played) return;
            Team home = world.Team(tie.HomeId);
            Team away = world.Team(tie.AwayId);
            int seed = Career.SeedFor(save, 900 + tie.Round + (tie.Replay ? 50 : 0), tie.HomeId, tie.AwayId);
            Tactics homeTactics = Career.AiTactics(home, seed);
            Tactics awayTactics = Career.AiTactics(away, seed + 17);
            MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home, tie.Date),
                ClubEngine.PrepareTeam(save, away, tie.Date),
                homeTactics, awayTactics, seed,
                ClubEngine.MatchLineup(save, home, homeTactics, tie.Date),
                ClubEngine.MatchLineup(save, away, awayTactics, tie.Date));
            tie.Played = true;
            tie.HomeGoals = result.HomeGoals;
            tie.AwayGoals = result.AwayGoals;
            ClubEngine.ApplyMatchLoad(save, home, result.HomeAppeared, result, tie.HomeId, false, tie.Date);
            ClubEngine.ApplyMatchLoad(save, away, result.AwayAppeared, result, tie.AwayId, false, tie.Date);
            if (NeedsReplay(tie)) EnsureReplay(save, tie);
        }

        /// <summary>本轮是否已经全部结束（含重赛），结束时抽出下一轮对阵。返回是否推进。</summary>
        public static bool Advance(World world, SaveGame save)
        {
            CupState cup = save.Cup;
            if (cup == null) return false;
            List<Fixture> current = cup.Fixtures.Where(f => f.Round == cup.Stage).ToList();
            if (current.Count == 0) return false;
            if (current.Any(f => !f.Played)) return false;
            if (cup.Replays.Any(f => f.Round == cup.Stage && !f.Played)) return false;

            List<string> winners = current.Select(f => TieWinner(world, save, f)).ToList();

            if (cup.Stage >= 5)
            {
                if (winners.Count != 1)
                    throw new InvalidOperationException("杯赛决赛应只有 1 个胜者，实际为 " + winners.Count);
                cup.Finished = true;
                cup.Champion = winners[0];
                Team champion = world.Team(cup.Champion);
                ClubEngine.AddMessage(save, "足协", "cup", cup.Name + " 冠军",
                    (champion != null ? champion.Name : cup.Champion) + " 夺得" + cup.Name + "。");
                return true;
            }

            if (cup.Stage == 1)
            {
                winners.AddRange(cup.ByeIds);
                if (winners.Count != 16)
                    throw new InvalidOperationException("杯赛预选赛后应产生 16 强，实际为 " + winners.Count + " 队（预选场次=" +
                        current.Count + "，轮空=" + cup.ByeIds.Count + "，参赛队=" + cup.TeamIds.Count + "）");
            }
            if (winners.Count % 2 != 0)
                throw new InvalidOperationException("杯赛本轮晋级队数为奇数：" + winners.Count);
            Shuffle(winners, new Rng(HashCup("cup-next:" + save.Season + ":" + cup.Name + ":" + cup.Stage)));
            int nextStage = cup.Stage + 1;
            for (int i = 0; i + 1 < winners.Count; i += 2)
                cup.Fixtures.Add(NewTie(save, winners[i], winners[i + 1], nextStage));
            cup.Stage = nextStage;
            return true;
        }

        private static void SimulateToEnd(World world, SaveGame save)
        {
            int guard = 0;
            while (!save.Cup.Finished && guard++ < 24)
            {
                foreach (Fixture tie in save.Cup.Fixtures.Where(f => !f.Played).ToList()) SimulateTie(world, save, tie);
                foreach (Fixture replay in save.Cup.Replays.Where(f => !f.Played).ToList()) SimulateTie(world, save, replay);
                if (!Advance(world, save)) break;
            }
        }

        /// <summary>这一组对阵的最终胜者：有重赛就看重赛，否则按本场比分/加时/点球。</summary>
        public static string TieWinner(World world, SaveGame save, Fixture tie)
        {
            Fixture replay = ReplayFor(save, tie);
            return WinnerId(world, save, replay != null ? replay : tie);
        }

        private static string WinnerId(World world, SaveGame save, Fixture tie)
        {
            if (tie.HomeGoals > tie.AwayGoals) return tie.HomeId;
            if (tie.AwayGoals > tie.HomeGoals) return tie.AwayId;
            if (!tie.ExtraTimePlayed)
            {
                tie.ExtraTimePlayed = true;
                Rng extra = new Rng(HashCup("extra:" + save.Season + ":" + tie.HomeId + ":" + tie.AwayId));
                tie.HomeExtraGoals = extra.Next(100) < 24 ? 1 : 0;
                tie.AwayExtraGoals = extra.Next(100) < 22 ? 1 : 0;
                if (tie.HomeExtraGoals > tie.AwayExtraGoals) return tie.HomeId;
                if (tie.AwayExtraGoals > tie.HomeExtraGoals) return tie.AwayId;
            }
            else if (tie.HomeExtraGoals > tie.AwayExtraGoals) return tie.HomeId;
            else if (tie.AwayExtraGoals > tie.HomeExtraGoals) return tie.AwayId;
            Rng rng = new Rng(HashCup("pen:" + save.Season + ":" + tie.HomeId + ":" + tie.AwayId));
            int hp = 3 + rng.Next(3);
            int ap = 3 + rng.Next(3);
            while (hp == ap)
            {
                if (rng.Next(2) == 0) hp++; else ap++;
            }
            tie.HomePenalties = hp;
            tie.AwayPenalties = ap;
            return hp > ap ? tie.HomeId : tie.AwayId;
        }

        private static void Shuffle<T>(List<T> list, Rng rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T temp = list[i]; list[i] = list[j]; list[j] = temp;
            }
        }

        private static int HashCup(string text)
        {
            return ClubEngine.Hash(text);
        }
    }
}
