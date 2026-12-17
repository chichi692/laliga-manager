using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 人际关系：球员为什么不满、不满到什么程度、接下来会做什么。
    ///
    /// 核心不是“连续 N 轮没首发”，而是：
    ///   压力 = 出场落差 + 地位 + 合同 + 球队成绩 + 性格 + 失信记录 + 派系情绪 − 安抚
    /// 压力超过个人阈值后进入行动阶梯：
    ///   1 私下表达 → 2 队长/队友介入 → 3 经纪人放话 → 4 公开不满 → 5 转会申请 → 6 罢训
    /// 4 级以上是低概率事件；每次互动都会写进记忆，承诺不兑现会一直影响信任。
    /// 所有球队共用这一套逻辑；AI 队只保存有情绪变化的球员，避免存档膨胀。
    /// </summary>
    public static class Relations
    {
        public static readonly string[] LevelNames = { "", "私下表达", "队长介入", "经纪人放话", "公开不满", "转会申请", "罢训" };

        private static readonly string[] Traits = { "职业", "急躁", "沉默" };

        /* ------------------------------------------------------------------ */
        /* 状态                                                                */
        /* ------------------------------------------------------------------ */

        public static ActorState Ensure(SaveGame save, Player player, Team team)
        {
            if (save.Actors == null) save.Actors = new Dictionary<string, ActorState>();
            ActorState actor;
            if (save.Actors.TryGetValue(player.Id, out actor)) return actor;

            actor = new ActorState();
            actor.Id = player.Id;
            actor.Kind = team != null && team.Id == save.TeamId && save.CaptainId == player.Id ? "captain" : "player";
            actor.Trust = 50 + Trait(player) * -4;
            actor.Respect = 50;
            actor.Patience = 100;
            save.Actors[player.Id] = actor;
            return actor;
        }

        public static ActorState ActorOf(SaveGame save, string playerId)
        {
            ActorState actor;
            if (save.Actors != null && save.Actors.TryGetValue(playerId, out actor)) return actor;
            return null;
        }

        /// <summary>性格：0 职业（克制）、1 急躁（容易炸）、2 沉默（憋得久）。</summary>
        public static int Trait(Player player)
        {
            return Math.Abs(ClubEngine.Hash("trait:" + player.Id)) % 3;
        }

        public static string TraitLabel(Player player)
        {
            return Traits[Trait(player)];
        }

        /// <summary>个人阈值：急躁的人更早翻脸，沉默的人憋得更久。</summary>
        public static int Threshold(Player player)
        {
            int trait = Trait(player);
            return trait == 1 ? 45 : trait == 2 ? 62 : 55;
        }

        public static int LevelOf(SaveGame save, Player player)
        {
            ActorState actor = ActorOf(save, player.Id);
            return actor != null ? actor.Level : 0;
        }

        public static string LevelName(int level)
        {
            if (level <= 0) return "正常";
            return level < LevelNames.Length ? LevelNames[level] : "罢训";
        }

        /* ------------------------------------------------------------------ */
        /* 压力                                                                */
        /* ------------------------------------------------------------------ */

        public static int Pressure(SaveGame save, Team team, Player player)
        {
            ActorState actor = Ensure(save, player, team);
            return PressureValue(save, team, player, RankOf(team, player), actor);
        }

        /// <summary>不创建 actor 的压力计算，供全联赛周结算使用。</summary>
        public static int PressureValue(SaveGame save, Team team, Player player, int rank, ActorState actor)
        {
            int missed;
            save.MissedRounds.TryGetValue(player.Id, out missed);
            // 主力被按在板凳上和替补长期没机会，感受是不一样的。
            int missedSlope = rank <= 11 ? 10 : rank <= 16 ? 6 : 2;
            int pressure = Math.Min(60, missed * missedSlope);

            if (rank <= 11) pressure += 14;          // 主力被按在板凳上
            else if (rank <= 16) pressure += 8;      // 轮换球员
            else pressure -= 8;                      // 边缘球员本来就少有机会

            if (ClubEngine.ContractEnd(save, player) - save.Season <= 1) pressure += 6;   // 合同年
            if (team != null && team.Id == save.TeamId) pressure += RecentDefeats(save) * 3;
            pressure += Trait(player) == 1 ? 8 : Trait(player) == 2 ? 2 : 0;
            if (actor != null)
            {
                pressure += Math.Min(18, actor.BrokenPromises * 6);
                pressure -= actor.Comfort;
            }

            // 派系情绪：同一拨人的领袖已经公开不满时，其他人也会跟着起念头。
            if (team != null && player.Id != FactionLeaderId(save, team, player))
            {
                ActorState leader = ActorOf(save, FactionLeaderId(save, team, player));
                if (leader != null && leader.Level >= 2) pressure += 5;
            }
            return Clamp(pressure, 0, 100);
        }

        public static int RankOf(Team team, Player player)
        {
            if (team == null) return 20;
            int rank = 1;
            foreach (Player other in team.Players.OrderByDescending(p => p.Overall))
            {
                if (other.Id == player.Id) return rank;
                rank++;
            }
            return rank;
        }

        public static Dictionary<string, int> Ranks(Team team)
        {
            Dictionary<string, int> ranks = new Dictionary<string, int>();
            if (team == null) return ranks;
            int rank = 1;
            foreach (Player player in team.Players.OrderByDescending(p => p.Overall))
                ranks[player.Id] = rank++;
            return ranks;
        }

        private static int RecentDefeats(SaveGame save)
        {
            if (save.FormResults == null) return 0;
            int defeats = 0;
            foreach (ResultRecord record in save.FormResults.Take(3))
                if (ClubEngine.OutcomeOf(record) == "L") defeats++;
            return defeats;
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        /* ------------------------------------------------------------------ */
        /* 派系（只用于压力与展示，真正的分组在 LeagueLife 里维护）              */
        /* ------------------------------------------------------------------ */

        public static string FactionGroup(Team team, Player player)
        {
            string nation = InternationalEngine.NationOf(team, player);
            string home = InternationalEngine.LeagueNation(team != null ? team.LeagueId : "");
            if (nation == home) return "本土帮";
            if (nation == "巴西" || nation == "阿根廷" || nation == "乌拉圭") return "南美帮";
            return "欧陆帮";
        }

        public static string FactionLeaderId(SaveGame save, Team team, Player player)
        {
            if (team == null) return "";
            string group = FactionGroup(team, player);
            Player leader = team.Players
                .Where(p => FactionGroup(team, p) == group)
                .OrderByDescending(p => p.Overall + (p.Age >= 29 ? 3 : 0))
                .FirstOrDefault();
            return leader != null ? leader.Id : "";
        }

        /* ------------------------------------------------------------------ */
        /* 每周结算                                                            */
        /* ------------------------------------------------------------------ */

        /// <summary>整轮结束后给玩家队调用（测试和存档迁移也会用到）。</summary>
        public static void Weekly(World world, SaveGame save)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return;
            EnsureCaptain(save, team);
            List<string> lineup = save.LastLineup != null && save.LastLineup.Count > 0
                ? save.LastLineup : ClubEngine.MatchLineup(save, team, save.Tactics);
            List<string> lines = ProcessTeam(world, save, team, lineup, true);
            WriteDigest(save, lines);
        }

        /// <summary>
        /// 一支球队的关系结算：全联赛通用。返回玩家队需要写进简报的句子。
        /// </summary>
        public static List<string> ProcessTeam(World world, SaveGame save, Team team, List<string> lineup, bool isUser)
        {
            List<string> lines = new List<string>();
            if (team == null) return lines;
            if (isUser) EnsureCaptain(save, team);

            Dictionary<string, int> ranks = Ranks(team);
            int maxNews = 2;
            foreach (Player player in team.Players.OrderByDescending(p => p.Overall))
            {
                if (!ClubEngine.Available(save, player)) continue;
                bool started = lineup != null && lineup.Contains(player.Id);
                ActorState actor = ActorOf(save, player.Id);
                int rank = ranks.ContainsKey(player.Id) ? ranks[player.Id] : 20;
                int pressure = PressureValue(save, team, player, rank, actor);

                if (started)
                {
                    if (actor != null)
                    {
                        actor.Level = 0;
                        actor.LevelRound = save.CurrentRound;
                        actor.Patience = Math.Min(100, actor.Patience + 20);
                        actor.Grievances.RemoveAll(g => g.Type == "minutes" && g.Pressure < 40);
                        RemoveOldGrievance(actor, pressure);
                        if (isUser)
                        {
                            actor.Comfort = Math.Max(0, actor.Comfort - 4);
                            lines.Add(player.Name + " 回到首发。");
                        }
                    }
                    SyncStatus(save, player, 0);
                    continue;
                }

                // 玩家/全联赛共用：只在有压力时创建 actor，避免 AI 全队都存一份。
                if (actor == null)
                {
                    if (pressure < Threshold(player)) continue;
                    actor = Ensure(save, player, team);
                    pressure = PressureValue(save, team, player, rank, actor);
                }

                Grievance grievance = GrievanceOf(actor, "minutes");
                grievance.Pressure = pressure;
                if (grievance.Since == 0) grievance.Since = save.CurrentRound;

                int threshold = Threshold(player);
                int since = save.CurrentRound - actor.LevelRound;
                string before = LevelName(actor.Level);

                if (actor.Level == 0 && pressure >= threshold)
                {
                    actor.Level = 1;
                    actor.LevelRound = save.CurrentRound;
                    actor.Patience = Math.Max(40, actor.Patience - 10);
                    if (isUser) lines.Add(LevelOneText(player, team, actor, pressure));
                }
                else if (actor.Level >= 1 && since >= 2)
                {
                    if (actor.Level < 3 && pressure >= threshold + 10)
                    {
                        actor.Level++;
                        actor.LevelRound = save.CurrentRound;
                        actor.Patience = Math.Max(20, actor.Patience - 15);
                        if (isUser)
                            lines.Add(actor.Level == 2 ? LevelTwoText(player, team, actor) : LevelThreeText(player, actor));
                    }
                    else if (actor.Level >= 3 && actor.Level < 6 && pressure >= threshold + 18)
                    {
                        // 4-6 级：极低概率。一级一级走，连续压榨才会看到。
                        double chance = actor.Level == 3 ? 0.02 : actor.Level == 4 ? 0.006 : 0.001;
                        if (!isUser) chance *= 0.25;
                        Rng rng = new Rng(ClubEngine.Hash("escalate:" + save.Season + ":" + save.CurrentRound + ":" + player.Id));
                        if (rng.NextDouble() < chance)
                        {
                            actor.Level++;
                            actor.LevelRound = save.CurrentRound;
                            actor.Patience = Math.Max(0, actor.Patience - 20);
                            if (actor.Level == 4) actor.Public = true;
                            if (isUser) lines.Add(HighLevelText(player, actor));
                            else if (actor.Level >= 4 && maxNews > 0 && player.Overall >= 81 && team.Strength >= 74)
                            {
                                maxNews--;
                                AiDramaNews(world, save, team, player, actor.Level);
                            }
                        }
                    }
                    else if (pressure < threshold - 12 || actor.Patience >= 90)
                    {
                        actor.Level = Math.Max(0, actor.Level - 1);
                        actor.LevelRound = save.CurrentRound;
                        if (actor.Level < 4) actor.Public = false;
                        if (isUser) lines.Add(player.Name + " 的情绪缓和了一些，" + LevelName(actor.Level) + "的状态结束。");
                    }
                }
                else if (actor.Level == 0 && pressure < threshold - 10)
                {
                    actor.Level = 0;
                }

                if (actor.Level != 0 && actor.Level != 1 && before == LevelName(actor.Level)) { /* nothing */ }
                SyncStatus(save, player, actor.Level);

                if (!isUser && actor.Level == 0)
                {
                    // AI 队里已经没有情绪的人不用一直存着。
                    save.Actors.Remove(player.Id);
                }
            }

            // 玩家队的承诺到期检查（正式比赛里由 ApplyMatchAftermath 处理，这里兜底）。
            if (isUser)
            {
                foreach (KeyValuePair<string, ActorState> pair in save.Actors.ToList())
                {
                    ActorState actor = pair.Value;
                    if (actor.PromisedRound < 0 || actor.PromisedRound > save.CurrentRound) continue;
                    Player player = team.Players.FirstOrDefault(p => p.Id == actor.Id);
                    actor.PromisedRound = -1;
                    if (player == null) continue;
                    bool started = lineup != null && lineup.Contains(player.Id);
                    if (started)
                    {
                        actor.Trust = Math.Min(100, actor.Trust + 12);
                        actor.Comfort = Math.Min(30, actor.Comfort + 10);
                        Remember(actor, save, "promise_kept", +12, "承诺兑现");
                    }
                    else
                    {
                        actor.Trust = Math.Max(0, actor.Trust - 18);
                        actor.BrokenPromises++;
                        actor.Level = Math.Max(actor.Level, 1);
                        actor.LevelRound = save.CurrentRound;
                        Remember(actor, save, "promise_broken", -18, "承诺没有兑现");
                        lines.Add(player.Name + " 你没有兑现让他首发的承诺，他对你的信任明显下降。");
                    }
                }
            }
            return lines;
        }

        private static void RemoveOldGrievance(ActorState actor, int pressure)
        {
            if (pressure < 30 && actor.Grievances.Count > 0)
                actor.Grievances.RemoveAll(g => g.Type == "minutes" && g.Pressure < 30);
        }

        private static void SyncStatus(SaveGame save, Player player, int level)
        {
            if (level >= 1)
            {
                if (!save.Unhappy.Contains(player.Id)) save.Unhappy.Add(player.Id);
            }
            else save.Unhappy.Remove(player.Id);

            if (level >= 5)
            {
                if (!save.TransferRequests.Contains(player.Id)) save.TransferRequests.Add(player.Id);
            }
            else save.TransferRequests.Remove(player.Id);
        }

        private static void AiDramaNews(World world, SaveGame save, Team team, Player player, int level)
        {
            string[] outlets = { "每日体育", "足球快讯", "转会观察" };
            NewsArticle article = new NewsArticle();
            article.Id = "drama:" + save.Season + ":" + save.CurrentRound + ":" + team.Id + ":" + player.Id + ":" + save.NewsArticles.Count;
            article.Source = outlets[Math.Abs(ClubEngine.Hash(player.Id)) % outlets.Length];
            article.Title = team.Short + " " + player.Name + " " + (level == 4 ? "公开表达不满" : level == 5 ? "递交转会申请" : "拒绝训练");
            article.Body = level == 4
                ? player.Name + " 在采访中暗示对出场时间不满，更衣室的气氛正在变差。"
                : level == 5
                    ? player.Name + " 的经纪人确认，球员已经向俱乐部递交了转会申请。"
                    : player.Name + " 今天没有出现在训练场，俱乐部内部正在处理这次冲突。";
            article.Deck = "更衣室动态";
            article.Byline = article.Source;
            article.Category = "更衣室";
            article.Tone = "loss";
            article.ClubId = team.Id;
            article.Competition = "俱乐部";
            article.FixtureKey = "";
            article.Season = save.Season;
            article.Paragraphs = new List<string> { article.Body };
            article.Round = save.CurrentRound;
            article.Date = Career.RoundDate(save, Math.Max(1, save.CurrentRound)).ToString("yyyy-MM-dd");
            save.NewsArticles.Insert(0, article);
            save.News.Insert(0, article.Source + "：" + article.Title);
            Newsroom.Trim(save);
            while (save.News.Count > 80) save.News.RemoveAt(save.News.Count - 1);
        }

        private static void WriteDigest(SaveGame save, List<string> lines)
        {
            if (lines == null || lines.Count == 0) return;
            int take = Math.Min(3, lines.Count);
            string body = string.Join(" ", lines.Take(take).ToArray());
            if (lines.Count > take) body += " 还有 " + (lines.Count - take) + " 条变化，去「办公室 · 动态」查看。";
            ClubEngine.AddMessage(save, "更衣室", "morale", "更衣室简报 · 第 " + save.CurrentRound + " 轮", body);
        }

        private static Grievance GrievanceOf(ActorState actor, string type)
        {
            Grievance grievance = actor.Grievances.FirstOrDefault(g => g.Type == type);
            if (grievance == null)
            {
                grievance = new Grievance();
                grievance.Type = type;
                actor.Grievances.Add(grievance);
            }
            return grievance;
        }

        public static void Remember(ActorState actor, SaveGame save, string type, int delta, string note)
        {
            RelationshipMemory memory = new RelationshipMemory();
            memory.Round = save.CurrentRound;
            memory.Type = type;
            memory.Delta = delta;
            memory.Note = note;
            actor.Memories.Insert(0, memory);
            while (actor.Memories.Count > 6) actor.Memories.RemoveAt(actor.Memories.Count - 1);
            if (!actor.Id.Equals(save.TeamId, StringComparison.Ordinal) && actor.Kind != "player") { }
        }

        /* ------------------------------------------------------------------ */
        /* 文案：同一件事按性格/处境换说法                                       */
        /* ------------------------------------------------------------------ */

        private static string LevelOneText(Player player, Team team, ActorState actor, int pressure)
        {
            int trait = Trait(player);
            if (trait == 1)
                return player.Name + " 在训练里明显带着情绪，几次对抗下脚很重；他跟助教说“我状态没问题，凭什么不让我上”。";
            if (trait == 2)
                return player.Name + " 没有当面说什么，只是训练结束后一个人留在场边加练，队友都能看出来他不高兴。";
            return player.Name + " 训练后主动找到你，说他理解轮换，但希望周末能拿到机会——他觉得自己还能帮上忙。";
        }

        private static string LevelTwoText(Player player, Team team, ActorState actor)
        {
            string captainName = team.Players
                .Where(p => p.Id != player.Id)
                .OrderByDescending(p => p.Overall + (p.Age >= 29 ? 2 : 0))
                .Select(p => p.Name).FirstOrDefault();
            return player.Name + " 把情绪带进了更衣室，已经有队友在替他说话" +
                (string.IsNullOrEmpty(captainName) ? "" : "，" + captainName + " 也觉得该给他一个说法") + "。";
        }

        private static string LevelThreeText(Player player, ActorState actor)
        {
            return "有记者透露，" + player.Name + " 的经纪人对现状“非常不满”，正在为他寻找下家。俱乐部内部有人担心这会变成公开的转会闹剧。";
        }

        private static string HighLevelText(Player player, ActorState actor)
        {
            if (actor.Level == 4)
                return player.Name + " 赛后接受采访时公开表达了对出场时间的不满，全队士气受到影响。";
            if (actor.Level == 5)
                return player.Name + " 正式递交了转会申请。"
                    + (actor.BrokenPromises > 0 ? "他说，是因为你一次次没有兑现承诺。" : "他说自己需要一个新的开始。");
            return player.Name + " 今天没有参加训练，主动拒绝出场——更衣室和董事会都被这件事震动了。";
        }

        /* ------------------------------------------------------------------ */
        /* 队长                                                                */
        /* ------------------------------------------------------------------ */

        public static void EnsureCaptain(SaveGame save, Team team)
        {
            if (team == null) return;
            if (!string.IsNullOrEmpty(save.CaptainId) && team.Players.Any(p => p.Id == save.CaptainId)) return;
            Player captain = team.Players
                .Where(p => p.Age >= 26)
                .OrderByDescending(p => p.Overall + (p.Age >= 29 ? 2 : 0))
                .FirstOrDefault();
            if (captain == null) captain = team.Players.OrderByDescending(p => p.Overall).FirstOrDefault();
            if (captain == null) return;
            save.CaptainId = captain.Id;
            ActorState actor = Ensure(save, captain, team);
            actor.Kind = "captain";
        }

        public static Player Captain(SaveGame save, Team team)
        {
            if (team == null) return null;
            EnsureCaptain(save, team);
            return team.Players.FirstOrDefault(p => p.Id == save.CaptainId);
        }

        public static int CaptainTrust(SaveGame save, Team team)
        {
            ActorState actor = ActorOf(save, save.CaptainId);
            return actor != null ? actor.Trust : 50;
        }

        /* ------------------------------------------------------------------ */
        /* 互动                                                                */
        /* ------------------------------------------------------------------ */

        public static string Talk(World world, SaveGame save, Player player, string action)
        {
            Team team = world.Team(save.TeamId);
            if (team == null || player == null) return "找不到球员。";
            ActorState actor = Ensure(save, player, team);
            if (actor.LastTalkRound == save.CurrentRound)
                return "这一轮已经和 " + player.Name + " 谈过了，先让他消化一下。";
            actor.LastTalkRound = save.CurrentRound;
            int morale = ClubEngine.MoraleFor(save, player);

            if (action == "comfort")
            {
                actor.Comfort = Math.Min(30, actor.Comfort + 16);
                actor.Trust = Math.Min(100, actor.Trust + 6);
                actor.Patience = Math.Min(100, actor.Patience + 15);
                ClubEngine.SetMorale(save, player, morale + 5);
                Remember(actor, save, "comfort", +6, "你安抚了他");
                return "你和 " + player.Name + " 聊了很久，答应会认真考虑他的出场时间。他的情绪平稳了一些。";
            }
            if (action == "warn")
            {
                actor.Trust = Math.Max(0, actor.Trust - 8);
                actor.Respect = Math.Min(100, actor.Respect + 3);
                actor.Level = Math.Max(0, actor.Level - 1);
                actor.LevelRound = save.CurrentRound;
                actor.Patience = Math.Max(10, actor.Patience - 20);
                ClubEngine.SetMorale(save, player, morale - 6);
                Remember(actor, save, "warn", -8, "你警告了他");
                return "你警告 " + player.Name + " 不要在更衣室里制造噪音。他表面上接受了，但记住了这次谈话。";
            }
            if (action == "mediate")
            {
                Player captain = Captain(save, team);
                ActorState captainActor = captain != null ? ActorOf(save, captain.Id) : null;
                if (captain == null || captain.Id == player.Id)
                    return "队长不在这件事里，让他去调解更合适。";
                int trust = captainActor != null ? captainActor.Trust : 50;
                if (trust < 55)
                    return "队长自己也对现状有意见，你让他去调解 " + player.Name + "，效果适得其反。";
                actor.Level = Math.Max(0, actor.Level - 1);
                actor.LevelRound = save.CurrentRound;
                actor.Comfort = Math.Min(30, actor.Comfort + 12);
                actor.Trust = Math.Min(100, actor.Trust + 3);
                Remember(actor, save, "mediate", +3, captain.Name + " 出面调解");
                return captain.Name + " 找 " + player.Name + " 谈过之后，更衣室的气氛缓和了不少。";
            }
            return "";
        }

        /// <summary>供界面显示：这名球员当前的诉求描述。</summary>
        public static string GrievanceText(SaveGame save, Team team, Player player)
        {
            ActorState actor = ActorOf(save, player.Id);
            if (actor == null || actor.Level <= 0) return "";
            Grievance grievance = actor.Grievances.FirstOrDefault(g => g.Type == "minutes");
            int pressure = grievance != null ? grievance.Pressure : Pressure(save, team, player);
            return LevelName(actor.Level) + " · 压力 " + pressure;
        }
    }
}
