using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 全联赛的“场外生活”：董事会承诺清单、更衣室派系、教练组信任。
    /// 关系系统（Relations）负责球员个人，这里负责球队层面的群体与承诺。
    /// </summary>
    public static class LeagueLife
    {
        public static readonly string[] FactionNames = { "本土帮", "南美帮", "欧陆帮" };

        /* ------------------------------------------------------------------ */
        /* 赛季初始化                                                          */
        /* ------------------------------------------------------------------ */

        public static void EnsureSeason(World world, SaveGame save)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return;
            if (save.CoachTrust <= 0) save.CoachTrust = 55;
            save.Factions = BuildFactions(team, save);

            // 每个新赛季重新给董事会一份承诺清单：赛季目标 + 年轻球员培养。
            save.BoardPromises = new List<BoardPromise>();
            int total = Math.Max(1, Career.TotalRounds(save));
            BoardPromise objective = new BoardPromise();
            objective.Type = "objective";
            objective.Description = "赛季结束时排名进入前 " + save.ObjectiveRank + " 名";
            objective.Target = save.ObjectiveRank;
            objective.Progress = Career.UserPosition(world, save);
            objective.CreatedRound = 0;
            objective.DueRound = total;
            objective.Reward = 5;
            objective.Penalty = 6;
            save.BoardPromises.Add(objective);

            BoardPromise youth = new BoardPromise();
            youth.Type = "youth";
            youth.Description = "让 23 岁以下球员本赛季累计出场达到 12 次";
            youth.Target = 12;
            youth.Progress = YouthAppearances(team, save);
            youth.CreatedRound = 0;
            youth.DueRound = total;
            youth.Reward = 3;
            youth.Penalty = 3;
            save.BoardPromises.Add(youth);

            Relations.EnsureCaptain(save, team);
            foreach (Player player in team.Players)
                Relations.Ensure(save, player, team);
        }

        public static int YouthAppearances(Team team, SaveGame save)
        {
            if (team == null || save.SeasonAppearances == null) return 0;
            int total = 0;
            foreach (Player player in team.Players)
            {
                if (player.Age > 23) continue;
                int apps;
                if (save.SeasonAppearances.TryGetValue(player.Id, out apps)) total += apps;
            }
            return total;
        }

        /* ------------------------------------------------------------------ */
        /* 派系                                                                */
        /* ------------------------------------------------------------------ */

        public static List<Faction> BuildFactions(Team team, SaveGame save)
        {
            List<Faction> result = new List<Faction>();
            if (team == null) return result;
            foreach (string name in FactionNames)
            {
                List<Player> members = team.Players
                    .Where(p => Relations.FactionGroup(team, p) == name)
                    .OrderByDescending(p => p.Overall).ToList();
                if (members.Count == 0) continue;
                Faction faction = new Faction();
                faction.Name = name;
                faction.MemberIds = members.Select(p => p.Id).ToList();
                faction.LeaderId = members[0].Id;
                double cohesion = 60;
                List<double> trusts = new List<double>();
                foreach (Player member in members)
                {
                    ActorState actor = Relations.ActorOf(save, member.Id);
                    if (actor != null) trusts.Add(actor.Trust);
                }
                if (trusts.Count > 0) cohesion = trusts.Average();
                ActorState leader = Relations.ActorOf(save, faction.LeaderId);
                if (leader != null) cohesion -= leader.Level * 5;
                faction.Cohesion = Math.Max(0, Math.Min(100, (int)Math.Round(cohesion)));
                result.Add(faction);
            }
            return result;
        }

        public static void RefreshFactions(World world, SaveGame save)
        {
            Team team = world.Team(save.TeamId);
            save.Factions = BuildFactions(team, save);
        }

        /* ------------------------------------------------------------------ */
        /* 每周：教练组信任、承诺进度、下一轮必胜承诺                          */
        /* ------------------------------------------------------------------ */

        public static void Weekly(World world, SaveGame save)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return;
            RefreshFactions(world, save);

            // 教练组信任：战绩 + 是否采纳分析组建议（后者在比赛界面单独结算）。
            int delta = 0;
            if (save.FormResults != null && save.FormResults.Count > 0)
            {
                ResultRecord last = save.FormResults[0];
                string outcome = ClubEngine.OutcomeOf(last);
                delta += outcome == "W" ? 1 : outcome == "D" ? 0 : -2;
                if (save.FormResults.Count >= 3 &&
                    save.FormResults.Take(3).All(r => ClubEngine.OutcomeOf(r) == "L")) delta -= 2;
            }
            if (delta != 0) AdjustCoachTrust(save, delta);

            foreach (BoardPromise promise in save.BoardPromises)
            {
                if (promise.Status != "open") continue;
                if (promise.Type == "youth") promise.Progress = YouthAppearances(team, save);
                else if (promise.Type == "objective") promise.Progress = Career.UserPosition(world, save);
                else if (promise.Type == "next_win" && save.CurrentRound >= promise.DueRound)
                    EvaluateNextWin(save, promise);
            }
        }

        private static void EvaluateNextWin(SaveGame save, BoardPromise promise)
        {
            ResultRecord result = save.Results != null
                ? save.Results.FirstOrDefault(r => r.Round == promise.DueRound) : null;
            if (result == null) return;
            bool won = result.GoalsFor > result.GoalsAgainst;
            promise.Status = won ? "kept" : "broken";
            int change = won ? promise.Reward : -promise.Penalty;
            save.Confidence = Math.Max(0, Math.Min(100, save.Confidence + change));
            ClubEngine.AddMessage(save, "董事会", "board", won ? "承诺兑现" : "承诺没有兑现",
                won ? "你说到做到，下一场拿下了。董事会对你的信任增加。"
                    : "你承诺下一场取胜，但没有做到。董事会把这次失约记在了账上。");
        }

        public static void AddPromise(SaveGame save, BoardPromise promise)
        {
            if (promise == null) return;
            save.BoardPromises.Add(promise);
        }

        public static BoardPromise AddNextWinPromise(SaveGame save)
        {
            BoardPromise promise = new BoardPromise();
            promise.Type = "next_win";
            promise.Description = "承诺下一轮联赛取胜";
            promise.Target = 1;
            promise.Progress = 0;
            promise.CreatedRound = save.CurrentRound;
            promise.DueRound = save.CurrentRound + 1;
            promise.Reward = 2;
            promise.Penalty = 4;
            save.BoardPromises.Add(promise);
            return promise;
        }

        public static void EvaluateSeason(World world, SaveGame save)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return;
            int position = Career.UserPosition(world, save);
            int youth = YouthAppearances(team, save);
            foreach (BoardPromise promise in save.BoardPromises)
            {
                if (promise.Status != "open") continue;
                if (promise.Type == "objective")
                {
                    promise.Progress = position;
                    promise.Status = position <= promise.Target ? "kept" : "broken";
                }
                else if (promise.Type == "youth")
                {
                    promise.Progress = youth;
                    promise.Status = youth >= promise.Target ? "kept" : "broken";
                }
                else
                {
                    promise.Status = "broken";
                }
                int change = promise.Status == "kept" ? promise.Reward : -promise.Penalty;
                save.Confidence = Math.Max(0, Math.Min(100, save.Confidence + change));
                ClubEngine.AddMessage(save, "董事会", "board",
                    promise.Status == "kept" ? "承诺兑现：" + promise.Description : "承诺失约：" + promise.Description,
                    promise.Status == "kept"
                        ? "赛季结束时，这份承诺完成了。董事会记下了你的兑现能力。"
                        : "赛季结束时，这份承诺没有完成。董事会把它写进了对你的评价。");
            }
        }

        /* ------------------------------------------------------------------ */
        /* 教练组信任                                                          */
        /* ------------------------------------------------------------------ */

        public static void AdjustCoachTrust(SaveGame save, int delta)
        {
            if (save == null) return;
            save.CoachTrust = Math.Max(0, Math.Min(100, save.CoachTrust + delta));
        }

        public static string CoachTrustLabel(SaveGame save)
        {
            if (save.CoachTrust >= 75) return "完全信任";
            if (save.CoachTrust >= 55) return "信任";
            if (save.CoachTrust >= 35) return "半信半疑";
            return "明显不满";
        }

        /// <summary>分析组报告的真实概率：教练组信任越高，情报越准。</summary>
        public static double ScoutAccuracy(SaveGame save)
        {
            return Math.Max(0.55, Math.Min(0.88, 0.62 + save.CoachTrust / 100.0 * 0.20));
        }

        /// <summary>年轻球员成长加成：教练组信任越高，训练质量越高。</summary>
        public static double GrowthBonus(SaveGame save)
        {
            return (save.CoachTrust - 55) * 0.002;
        }
    }
}
