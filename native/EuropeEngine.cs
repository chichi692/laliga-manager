using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 欧冠联赛阶段：36 队、8 轮。这里不模拟附加赛，联赛阶段前 8 名直接晋级。
    /// 赛程从 36 队轮转赛程中取前 8 轮，保证每队 8 个不同对手。
    /// </summary>
    public static class EuropeEngine
    {
        public const int Matchdays = 8;

        public static void Build(World world, SaveGame save)
        {
            EuropeState state = new EuropeState();
            List<string> picked = new List<string>();
            // 只有顶级联赛球队能参加欧冠；二级联赛球队绝不能补进 36 强。
            foreach (League league in world.Leagues.Where(l => l.Tier == 1))
            {
                foreach (Team team in world.TeamsByLeague[league.Id].OrderByDescending(t => t.Strength).Take(6))
                    if (!picked.Contains(team.Id)) picked.Add(team.Id);
            }
            foreach (Team team in world.Teams.OrderByDescending(t => t.Strength))
            {
                if (picked.Count >= 36) break;
                if (!picked.Contains(team.Id) && TopTierTeam(world, team)) picked.Add(team.Id);
            }
            state.TeamIds = picked.Take(36).ToList();
            state.Active = state.TeamIds.Contains(save.TeamId);
            List<Fixture> schedule = Engine.BuildSchedule(state.TeamIds, new List<string>());
            state.Fixtures = schedule.Where(f => f.Round <= Matchdays).ToList();

            for (int i = 0; i < state.Fixtures.Count; i++)
            {
                Fixture fixture = state.Fixtures[i];
                fixture.Date = SeasonCalendar.EuropeMatchdayDate(save, fixture.Round).ToString("yyyy-MM-dd");
            }
            state.CompletedMatchdays = 0;
            state.Finished = false;
            state.LeagueFinished = false;
            state.KnockoutStage = 0;
            state.UserAlive = state.Active;
            state.Champion = "";
            state.Knockout = new List<Fixture>();
            save.Europe = state;
            if (state.Active)
                ClubEngine.AddMessage(save, "欧足联", "europe", "欧冠联赛阶段赛程公布",
                    "你的球队进入欧冠 36 队联赛阶段，将进行 8 场比赛。前 8 名直接晋级淘汰赛。");
        }

        public static Fixture UserFixture(World world, SaveGame save)
        {
            if (save.Europe == null || !save.Europe.Active) return null;
            while (!save.Europe.Finished)
            {
                Fixture league = save.Europe.Fixtures
                    .Where(f => !f.Played && f.Involves(save.TeamId))
                    .OrderBy(f => f.Round).FirstOrDefault();
                if (league != null) return league;

                if (!save.Europe.LeagueFinished)
                {
                    foreach (Fixture pending in save.Europe.Fixtures.Where(f => !f.Played).ToList())
                        SimulateLeagueTie(world, save, pending);
                    save.Europe.CompletedMatchdays = Matchdays;
                    save.Europe.LeagueFinished = true;
                    BuildKnockout(world, save);
                }

                Fixture tie = save.Europe.Knockout
                    .Where(f => !f.Played && f.Involves(save.TeamId))
                    .OrderBy(f => f.Round).FirstOrDefault();
                if (tie != null) return tie;

                if (save.Europe.Knockout.Any(f => !f.Played))
                {
                    foreach (Fixture pending in save.Europe.Knockout.Where(f => !f.Played).ToList())
                        SimulateTie(world, save, pending);
                }
                AdvanceKnockout(world, save);
                if (!save.Europe.UserAlive && !save.Europe.Finished) SimulateToEnd(world, save);
            }
            return null;
        }

        public static string StageLabel(int round)
        {
            if (round == 0) return "联赛阶段";
            if (round == 1) return "附加赛";
            if (round == 2) return "1/8 决赛";
            if (round == 3) return "1/4 决赛";
            if (round == 4) return "半决赛";
            return "决赛";
        }

        public static List<TableRow> Table(World world, SaveGame save)
        {
            Dictionary<string, TableRow> rows = new Dictionary<string, TableRow>();
            if (save.Europe == null) return new List<TableRow>();
            foreach (string id in save.Europe.TeamIds)
                rows[id] = new TableRow { TeamId = id };
            foreach (Fixture fixture in save.Europe.Fixtures)
            {
                if (!fixture.Played) continue;
                TableRow home = rows[fixture.HomeId];
                TableRow away = rows[fixture.AwayId];
                home.Played++; away.Played++;
                home.GoalsFor += fixture.HomeGoals; home.GoalsAgainst += fixture.AwayGoals;
                away.GoalsFor += fixture.AwayGoals; away.GoalsAgainst += fixture.HomeGoals;
                if (fixture.HomeGoals > fixture.AwayGoals) { home.Won++; home.Points += 3; away.Lost++; }
                else if (fixture.HomeGoals < fixture.AwayGoals) { away.Won++; away.Points += 3; home.Lost++; }
                else { home.Drawn++; away.Drawn++; home.Points++; away.Points++; }
            }
            List<TableRow> table = Engine.SortTable(rows.Values.ToList());
            if (save.Europe.Fixtures.All(f => !f.Played))
                table = table.OrderByDescending(r => world.Team(r.TeamId).Strength).ToList();
            return table;
        }

        public static void ApplyUserResult(World world, SaveGame save, Fixture fixture, MatchResultData result)
        {
            if (save.Europe == null) return;
            bool league = save.Europe.Fixtures.Contains(fixture);
            fixture.Played = true;
            fixture.HomeGoals = result.HomeGoals;
            fixture.AwayGoals = result.AwayGoals;
            ClubEngine.ApplyMatchLoad(save, world.Team(fixture.HomeId), result.HomeAppeared, result, fixture.HomeId, fixture.HomeId == save.TeamId, fixture.Date);
            ClubEngine.ApplyMatchLoad(save, world.Team(fixture.AwayId), result.AwayAppeared, result, fixture.AwayId, fixture.AwayId == save.TeamId, fixture.Date);
            // 欧冠淘汰赛先结算加时/点球，再让新闻室按最终晋级者写稿。
            string winner = null;
            if (!league) winner = WinnerId(world, save, fixture);
            Newsroom.BuildMatchFeed(world, save, fixture, result, "欧冠");

            if (league)
            {
                foreach (Fixture other in save.Europe.Fixtures.Where(f => f.Round == fixture.Round && !f.Played).ToList())
                    SimulateLeagueTie(world, save, other);
                save.Europe.CompletedMatchdays = Math.Max(save.Europe.CompletedMatchdays, fixture.Round);
                if (save.Europe.Fixtures.All(f => f.Played))
                {
                    save.Europe.LeagueFinished = true;
                    BuildKnockout(world, save);
                }
            }
            else
            {
                if (winner == null) winner = WinnerId(world, save, fixture);
                if (winner != save.TeamId)
                {
                    save.Europe.UserAlive = false;
                    ClubEngine.AddMessage(save, "欧足联", "europe", "欧冠出局",
                        "球队在" + StageLabel(fixture.Round) + "被淘汰。");
                }
                foreach (Fixture other in save.Europe.Knockout.Where(f => f.Round == fixture.Round && !f.Played).ToList())
                    SimulateTie(world, save, other);
                AdvanceKnockout(world, save);
                if (!save.Europe.UserAlive && !save.Europe.Finished) SimulateToEnd(world, save);
            }
            string stageText = league ? "联赛阶段第 " + fixture.Round + " 轮" : StageLabel(fixture.Round);
            ClubEngine.AddMessage(save, "欧足联", "europe", "欧冠" + stageText + "战罢",
                "你的球队结束了本场欧冠比赛。");
            bool home = fixture.HomeId == save.TeamId;
            int gf = home ? fixture.HomeGoals : fixture.AwayGoals;
            int ga = home ? fixture.AwayGoals : fixture.HomeGoals;
            string outcome = league ? (gf > ga ? "W" : gf == ga ? "D" : "L") :
                (winner == save.TeamId ? "W" : "L");
            ClubEngine.ProcessUserMatch(world, save, fixture, result, "欧冠", stageText, outcome);
        }

        private static bool TopTierTeam(World world, Team team)
        {
            if (team == null || string.IsNullOrEmpty(team.LeagueId)) return false;
            League league;
            return world.LeagueById.TryGetValue(team.LeagueId, out league) && league.Tier == 1;
        }

        private static void SimulateLeagueTie(World world, SaveGame save, Fixture tie)
        {
            Team home = world.Team(tie.HomeId);
            Team away = world.Team(tie.AwayId);
            int seed = Career.SeedFor(save, 700 + tie.Round, tie.HomeId, tie.AwayId);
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
        }

        private static void SimulateTie(World world, SaveGame save, Fixture tie)
        {
            Team home = world.Team(tie.HomeId);
            Team away = world.Team(tie.AwayId);
            int seed = Career.SeedFor(save, 800 + tie.Round, tie.HomeId, tie.AwayId);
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
        }

        private static void BuildKnockout(World world, SaveGame save)
        {
            EuropeState state = save.Europe;
            List<TableRow> table = Table(world, save);
            if (table.Count < 24) return;
            state.KnockoutStage = 1;
            state.UserAlive = table.Take(8).Any(r => r.TeamId == save.TeamId);
            for (int i = 0; i < 8; i++)
                state.Knockout.Add(NewKnockoutTie(save, table[8 + i].TeamId, table[23 - i].TeamId, 1));
            state.UserAlive = state.UserAlive || state.Knockout.Any(f => f.Involves(save.TeamId));
        }

        private static Fixture NewKnockoutTie(SaveGame save, string home, string away, int stage)
        {
            Fixture fixture = new Fixture();
            fixture.HomeId = home;
            fixture.AwayId = away;
            fixture.Round = stage;
            DateTime earliest = SeasonCalendar.EuropeKnockoutDate(save, stage);
            DateTime date = SeasonCalendar.EarliestAvailableDate(save, new string[] { home, away }, earliest, 3);
            fixture.Date = date.ToString("yyyy-MM-dd");
            if (date.Date > earliest.Date) fixture.Note = "赛程避让 · 顺延至" + SeasonCalendar.WeekdayLabel(date);
            fixture.Played = false;
            return fixture;
        }

        private static void AdvanceKnockout(World world, SaveGame save)
        {
            EuropeState state = save.Europe;
            if (state.Knockout.Where(f => f.Round == state.KnockoutStage).Any(f => !f.Played)) return;
            List<Fixture> current = state.Knockout.Where(f => f.Round == state.KnockoutStage).ToList();
            if (current.Count == 0) return;
            List<string> winners = current.Select(f => WinnerId(world, save, f)).ToList();
            if (state.KnockoutStage >= 5)
            {
                state.Finished = true;
                state.Champion = winners[0];
                ClubEngine.AddMessage(save, "欧足联", "europe", "欧冠冠军",
                    (world.Team(state.Champion) != null ? world.Team(state.Champion).Name : state.Champion) + " 夺得欧冠冠军。");
                return;
            }
            if (state.KnockoutStage == 1)
            {
                List<TableRow> table = Table(world, save);
                winners.AddRange(table.Take(8).Select(r => r.TeamId));
            }
            Shuffle(winners, new Rng(ClubEngine.Hash("europe-ko:" + save.Season + ":" + state.KnockoutStage)));
            int next = state.KnockoutStage + 1;
            for (int i = 0; i + 1 < winners.Count; i += 2)
                state.Knockout.Add(NewKnockoutTie(save, winners[i], winners[i + 1], next));
            state.KnockoutStage = next;
        }

        private static void SimulateToEnd(World world, SaveGame save)
        {
            int guard = 0;
            while (!save.Europe.Finished && guard++ < 10)
            {
                foreach (Fixture tie in save.Europe.Knockout.Where(f => !f.Played).ToList()) SimulateTie(world, save, tie);
                AdvanceKnockout(world, save);
            }
        }

        private static string WinnerId(World world, SaveGame save, Fixture tie)
        {
            if (tie.HomeGoals > tie.AwayGoals) return tie.HomeId;
            if (tie.AwayGoals > tie.HomeGoals) return tie.AwayId;
            if (!tie.ExtraTimePlayed)
            {
                tie.ExtraTimePlayed = true;
                Rng extra = new Rng(ClubEngine.Hash("europe-extra:" + save.Season + ":" + tie.HomeId + ":" + tie.AwayId));
                tie.HomeExtraGoals = extra.Next(100) < 26 ? 1 : 0;
                tie.AwayExtraGoals = extra.Next(100) < 24 ? 1 : 0;
                if (tie.HomeExtraGoals > tie.AwayExtraGoals) return tie.HomeId;
                if (tie.AwayExtraGoals > tie.HomeExtraGoals) return tie.AwayId;
            }
            else if (tie.HomeExtraGoals > tie.AwayExtraGoals) return tie.HomeId;
            else if (tie.AwayExtraGoals > tie.HomeExtraGoals) return tie.AwayId;
            Rng rng = new Rng(ClubEngine.Hash("europe-pen:" + save.Season + ":" + tie.HomeId + ":" + tie.AwayId));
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

        public static int UserPosition(World world, SaveGame save)
        {
            List<TableRow> table = Table(world, save);
            return table.FindIndex(r => r.TeamId == save.TeamId) + 1;
        }
    }
}
