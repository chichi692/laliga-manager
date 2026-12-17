using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 国际比赛日窗口：赛季里安排三个窗口（9 月、11 月、春季），
    /// 每家俱乐部的主力会被国家队抽调，回来后体能下降、有小伤风险，
    /// 同时生成国家队战报和更衣室消息。
    /// </summary>
    public static class InternationalEngine
    {
        /// <summary>窗口落在第 5/9/13/27 轮（赛后开启，下一轮开赛前归队）。</summary>
        public static readonly int[] Windows = { 5, 9, 13, 27 };

        private static readonly string[] NationPool =
        {
            "巴西", "阿根廷", "法国", "葡萄牙", "德国", "荷兰", "英格兰", "意大利", "乌拉圭", "克罗地亚"
        };

        public static bool IsWindowRound(int round)
        {
            return Array.IndexOf(Windows, round) >= 0;
        }

        public static string WindowName(int round)
        {
            if (round == 5) return "9 月国际比赛日";
            if (round == 9) return "10 月国际比赛日";
            if (round == 13) return "11 月国际比赛日";
            if (round == 27) return "春季国际比赛日";
            return "国际比赛日";
        }

        public static string LeagueNation(string leagueId)
        {
            if (leagueId == "pl" || leagueId == "pl2") return "英格兰";
            if (leagueId == "laliga" || leagueId == "laliga2") return "西班牙";
            if (leagueId == "seriea" || leagueId == "seriea2") return "意大利";
            if (leagueId == "bundesliga" || leagueId == "bundesliga2") return "德国";
            if (leagueId == "ligue1" || leagueId == "ligue12") return "法国";
            return "西班牙";
        }

        /// <summary>球员国籍：六成本土，其余来自常见足球强国，按球员 ID 稳定生成。</summary>
        public static string NationOf(Team team, Player player)
        {
            if (player == null) return "西班牙";
            int hash = ClubEngine.Hash(player.Id + ":nation");
            if (hash % 100 < 62) return team != null ? LeagueNation(team.LeagueId) : "西班牙";
            return NationPool[(hash / 7) % NationPool.Length];
        }

        /// <summary>
        /// 窗口开启（第 5/13/27 轮之前的休赛周）：公布征召名单，算出国家队出场时间和归队状态。
        /// </summary>
        public static void BeginWindow(World world, SaveGame save, int round)
        {
            if (world == null || save == null) return;
            if (!IsWindowRound(round)) return;
            if (save.InternationalRound == round && save.InternationalDuty != null && save.InternationalDuty.Count > 0) return;

            save.InternationalRound = round;
            save.InternationalPending = true;
            save.InternationalDuty = new List<InternationalCallup>();
            save.InternationalLines = new List<string>();

            Rng rng = new Rng(ClubEngine.Hash("intl:" + save.Season + ":" + round));

            foreach (Team team in world.Teams)
            {
                if (team.Strength < 68) continue;
                List<Player> squad = team.Players.OrderByDescending(p => p.Overall).ToList();
                int picks = team.Id == save.TeamId ? 4 : 2 + rng.Next(2);
                int taken = 0;
                bool keeper = false;
                foreach (Player player in squad)
                {
                    if (taken >= picks) break;
                    if (!ClubEngine.Available(save, player)) continue;
                    if (player.Position == "GK")
                    {
                        if (keeper) continue;
                        keeper = true;
                    }
                    if (player.Overall < team.Strength - 3) continue;

                    int minutes = 90 + rng.Next(3) * 90;
                    int goals = rng.Next(100) < 16 ? 1 : 0;
                    if (player.Position == "ST" && rng.Next(100) < 12) goals++;
                    int fatigue = 9 + rng.Next(8) + (minutes >= 180 ? 4 : 0);
                    int injuryWeeks = rng.Next(100) < 8 ? 2 + rng.Next(3) : 0;

                    InternationalCallup callup = new InternationalCallup();
                    callup.PlayerId = player.Id;
                    callup.PlayerName = player.Name;
                    callup.TeamId = team.Id;
                    callup.Nation = NationOf(team, player);
                    callup.Minutes = minutes;
                    callup.Goals = goals;
                    callup.Fatigue = fatigue;
                    callup.InjuryWeeks = injuryWeeks;
                    save.InternationalDuty.Add(callup);

                    if (team.Id == save.TeamId)
                    {
                        string line = player.Name + " 入选" + callup.Nation + "国家队，窗口内出场 " + minutes + " 分钟" +
                            (goals > 0 ? "，打进 " + goals + " 球" : "") + "。";
                        if (injuryWeeks > 0) line += " 国家队比赛中受伤，预计缺阵 " + injuryWeeks + " 轮。";
                        save.InternationalLines.Add(line);
                    }
                    taken++;
                }
            }

            List<string> fixtures = new List<string>();
            List<string> nations = new List<string>(NationPool);
            nations.Add(LeagueNation(save.LeagueId));
            for (int i = 0; i < 3; i++)
            {
                int a = rng.Next(nations.Count);
                int b = rng.Next(nations.Count);
                if (b == a) b = (b + 1) % nations.Count;
                int ga = rng.Next(4);
                int gb = rng.Next(4);
                fixtures.Add(nations[a] + " " + ga + "-" + gb + " " + nations[b]);
            }
            save.InternationalLines.Add("国家队战报：" + string.Join("；", fixtures.ToArray()));

            string headline = WindowName(round) + "：征召名单公布";
            string body = save.InternationalLines.Count > 0
                ? string.Join(" ", save.InternationalLines.ToArray())
                : "本次窗口没有球员被国家队征召。";
            ClubEngine.AddMessage(save, "国家队", "international", headline, body);
            save.News.Insert(0, headline + " · " + string.Join("；", fixtures.ToArray()));

            List<string> own = save.InternationalDuty.Where(c => c.TeamId == save.TeamId).Select(c => c.PlayerName).ToList();
            if (own.Count > 0)
                save.News.Insert(0, "征召：" + string.Join("、", own.ToArray()) + " 赴国家队报到，归队后体能会下滑。");
        }

        /// <summary>窗口结束（窗口轮开赛前）：被征召球员回到俱乐部，扣体能、处理伤病。</summary>
        public static void EndWindow(World world, SaveGame save, int round)
        {
            if (save == null) return;
            // 如果某个窗口轮次因为延期被跳过，下一场开始时也必须把国脚送回来。
            if (!save.InternationalPending) return;
            save.InternationalPending = false;
            if (save.InternationalDuty == null) return;

            Team user = world != null ? world.Team(save.TeamId) : null;
            int injured = 0;
            foreach (InternationalCallup callup in save.InternationalDuty)
            {
                Player player = user != null && callup.TeamId == save.TeamId
                    ? user.Players.FirstOrDefault(p => p.Id == callup.PlayerId)
                    : null;
                if (player == null && world != null) player = world.Player(callup.PlayerId);
                if (player == null) continue;

                int fitness = ClubEngine.FitnessFor(save, player);
                save.Fitness[player.Id] = Math.Max(22, fitness - callup.Fatigue);
                ClubEngine.SetMorale(save, player, ClubEngine.MoraleFor(save, player) + 4);
                if (callup.InjuryWeeks > 0)
                {
                    injured++;
                    int existing;
                    save.Injuries.TryGetValue(player.Id, out existing);
                    save.Injuries[player.Id] = Math.Max(callup.InjuryWeeks, existing);
                }
            }

            List<string> own = save.InternationalDuty.Where(c => c.TeamId == save.TeamId).Select(c => c.PlayerName).ToList();
            if (own.Count > 0)
            {
                string body = string.Join("、", own.ToArray()) + " 已经归队，体能有所下滑" +
                    (injured > 0 ? "，其中有人带伤回来。" : "。") + " 轮换和恢复训练会很重要。";
                ClubEngine.AddMessage(save, "国家队", "international", "国脚归队", body);
                save.News.Insert(0, "国脚归队：" + string.Join("、", own.ToArray()) + " 回到俱乐部，体能需要恢复。");
            }
        }

        /// <summary>自家球员是否正随国家队征战（用于界面上的“国家队”标记）。</summary>
        public static bool OnDuty(SaveGame save, string playerId)
        {
            if (save == null || !save.InternationalPending || save.InternationalDuty == null) return false;
            return save.InternationalDuty.Any(c => c.TeamId == save.TeamId && c.PlayerId == playerId);
        }

        /// <summary>当前窗口里自家被征召的球员。</summary>
        public static List<InternationalCallup> Duty(SaveGame save)
        {
            if (save == null || save.InternationalDuty == null) return new List<InternationalCallup>();
            return save.InternationalDuty.Where(c => c.TeamId == save.TeamId).ToList();
        }
    }
}
