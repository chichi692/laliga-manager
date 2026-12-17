using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>
    /// 俱乐部经营层：转会、合同、青训、球迷、董事会/球员沟通。
    /// 这些规则刻意和网页版保持同一套经济尺度，但存档改成了原生 JSON。
    /// </summary>
    public static class ClubEngine
    {
        public const int MaxSquad = 26;
        public const int MinSquad = 16;
        public const int DismissConfidence = 20;

        /* ------------------------------------------------------------------ */
        /* 日期、伤病与战绩基础                                                */
        /* ------------------------------------------------------------------ */

        public static DateTime Today(SaveGame save)
        {
            DateTime parsed;
            if (save != null)
            {
                if (!string.IsNullOrEmpty(save.CurrentDate) && DateTime.TryParse(save.CurrentDate, out parsed))
                    return parsed.Date;
                if (save.RoundDates != null && save.RoundDates.Count > 0 && save.CurrentRound > 0)
                {
                    int index = Math.Min(save.RoundDates.Count, save.CurrentRound);
                    if (DateTime.TryParse(save.RoundDates[index - 1], out parsed)) return parsed.Date;
                }
                if (!string.IsNullOrEmpty(save.StartDate) && DateTime.TryParse(save.StartDate, out parsed))
                    return parsed.Date;
            }
            return new DateTime(2026, 8, 15);
        }

        public static string DateText(DateTime date)
        {
            return date.ToString("yyyy-MM-dd");
        }

        public static DateTime TargetDate(SaveGame save, string dateText)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(dateText) && DateTime.TryParse(dateText, out parsed)) return parsed.Date;
            return Today(save);
        }

        public static void AdvanceDate(SaveGame save, string dateText)
        {
            if (save == null) return;
            DateTime parsed;
            if (!DateTime.TryParse(dateText, out parsed)) return;
            DateTime current;
            if (!DateTime.TryParse(save.CurrentDate, out current) || parsed.Date > current.Date)
                save.CurrentDate = parsed.ToString("yyyy-MM-dd");
        }

        public static bool IsInjuredOn(SaveGame save, string playerId, string dateText)
        {
            if (save == null || string.IsNullOrEmpty(playerId)) return false;
            if (save.InjuryUntil != null && save.InjuryUntil.ContainsKey(playerId))
            {
                string untilText;
                DateTime until;
                if (save.InjuryUntil.TryGetValue(playerId, out untilText) &&
                    DateTime.TryParse(untilText, out until))
                {
                    DateTime target = TargetDate(save, dateText).Date;
                    if (until.Date <= target) return false;
                    string startText;
                    DateTime start;
                    if (save.InjuryStart != null && save.InjuryStart.TryGetValue(playerId, out startText) &&
                        DateTime.TryParse(startText, out start) && start.Date > target)
                        return false;
                    return true;
                }
            }
            // 兼容尚未迁移或正在读取的旧档。
            int weeks;
            if (save.Injuries != null && save.Injuries.TryGetValue(playerId, out weeks) && weeks > 0)
                return true;
            return false;
        }

        public static string InjuryUntilText(SaveGame save, string playerId)
        {
            if (save == null || save.InjuryUntil == null) return "";
            string text;
            return save.InjuryUntil.TryGetValue(playerId, out text) ? text : "";
        }

        public static int InjuryDaysLeft(SaveGame save, Player player, string dateText)
        {
            if (player == null || save == null || save.InjuryUntil == null) return 0;
            string text;
            DateTime until;
            if (!save.InjuryUntil.TryGetValue(player.Id, out text) || !DateTime.TryParse(text, out until)) return 0;
            int days = (int)Math.Ceiling((until.Date - TargetDate(save, dateText).Date).TotalDays);
            return Math.Max(0, days);
        }

        /// <summary>伤愈后回到球场时的体能上限：休息越久，恢复期越短；但不会直接回到 100。</summary>
        public static int ReturnFitnessCap(int days)
        {
            if (days <= 0) return 100;
            return Math.Max(60, 94 - days * 4 / 7);
        }

        public static void ApplyInjury(SaveGame save, Player player, int days, string baseDate)
        {
            if (save == null || player == null || days <= 0) return;
            if (save.InjuryStart == null) save.InjuryStart = new Dictionary<string, string>();
            if (save.InjuryUntil == null) save.InjuryUntil = new Dictionary<string, string>();
            DateTime from = TargetDate(save, baseDate);
            DateTime until = from.AddDays(days);
            DateTime start = from;
            string oldStart, oldUntil;
            DateTime parsed;
            bool wasInjured = false;
            if (save.InjuryUntil.TryGetValue(player.Id, out oldUntil) &&
                DateTime.TryParse(oldUntil, out parsed) && parsed.Date > from.Date)
            {
                wasInjured = true;
                if (parsed.Date > until.Date) until = parsed.Date;
            }
            if (wasInjured && save.InjuryStart.TryGetValue(player.Id, out oldStart) &&
                DateTime.TryParse(oldStart, out parsed) && parsed.Date < start)
                start = parsed.Date;
            save.InjuryStart[player.Id] = DateText(start);
            save.InjuryUntil[player.Id] = DateText(until);
            int totalDays = Math.Max(1, (int)(until.Date - start.Date).TotalDays);
            int cap = ReturnFitnessCap(totalDays);
            int fitness = FitnessFor(save, player);
            save.Fitness[player.Id] = Math.Min(fitness, cap);
            if (save.Injuries != null) save.Injuries.Remove(player.Id);
        }

        public static string OutcomeOf(ResultRecord record)
        {
            if (record == null) return "";
            if (!string.IsNullOrEmpty(record.Outcome)) return record.Outcome;
            if (record.GoalsFor > record.GoalsAgainst) return "W";
            if (record.GoalsFor == record.GoalsAgainst) return "D";
            return "L";
        }

        public static int CurrentStreak(SaveGame save, string outcome)
        {
            if (save == null || save.FormResults == null) return 0;
            int count = 0;
            foreach (ResultRecord record in save.FormResults)
            {
                if (record == null) continue;
                if (OutcomeOf(record) != outcome) break;
                count++;
            }
            return count;
        }

        /* ------------------------------------------------------------------ */
        /* 身价、工资、合同                                                    */
        /* ------------------------------------------------------------------ */

        public static double PlayerValue(Player player)
        {
            double baseValue = Math.Pow(2, (player.Overall - 60) / 6.2) * 3.8;
            double factor;
            if (player.Age <= 21) factor = 1.25;
            else if (player.Age <= 27) factor = 1.2;
            else if (player.Age <= 30) factor = 0.9;
            else if (player.Age <= 33) factor = 0.55;
            else factor = 0.3;
            return Math.Max(0.3, Math.Round(baseValue * factor * 10) / 10.0);
        }

        public static double AskingPrice(Player player)
        {
            return Math.Round(PlayerValue(player) * 1.2 * 10) / 10.0;
        }

        public static double SellingPrice(Player player)
        {
            return Math.Round(PlayerValue(player) * 0.8 * 10) / 10.0;
        }

        public static double PlayerWage(Player player)
        {
            return Math.Max(0.6, Math.Round(PlayerValue(player) * 0.09 * 10) / 10.0);
        }

        public static double PlayerWage(SaveGame save, Player player)
        {
            double wage;
            if (save != null && save.Wages.TryGetValue(player.Id, out wage)) return wage;
            return PlayerWage(player);
        }

        public static int WageAllowance(int strength)
        {
            return Math.Max(12, (int)Math.Round(18 + (strength - 60) * 2.5));
        }

        private static readonly Dictionary<string, int> FinanceTiers = new Dictionary<string, int>
        {
            { "real-madrid", 190 }, { "barcelona", 170 }, { "man-city", 210 }, { "psg", 220 },
            { "bayern", 180 }, { "liverpool", 165 }, { "man-united", 160 }, { "chelsea", 150 },
            { "arsenal", 145 }, { "tottenham", 120 }, { "atletico", 120 }, { "juventus", 115 },
            { "inter", 110 }, { "milan", 105 }, { "dortmund", 110 }, { "marseille", 80 },
            { "lyon", 75 }, { "napoli", 90 }, { "roma", 85 }, { "sevilla", 70 },
            { "betis", 55 }, { "valencia", 50 }, { "leverkusen", 75 }, { "leipzig", 70 }
        };

        public static int FinanceBudget(Team team)
        {
            int baseBudget = 45 + (int)(team.Strength * 0.8);
            int known;
            if (FinanceTiers.TryGetValue(team.Id, out known)) return Math.Max(baseBudget, known);
            return baseBudget;
        }

        public static int WageBill(Team team, SaveGame save = null)
        {
            if (team == null) return 0;
            double total = team.Players.Sum(p => PlayerWage(save, p));
            if (save != null)
            {
                foreach (LoanRecord loan in save.Loans)
                {
                    if (loan.LoanTeamId != team.Id) continue;
                    Player player = team.Players.FirstOrDefault(p => p.Id == loan.PlayerId);
                    if (player != null)
                        total -= PlayerWage(save, player) * (1 - loan.WageShare);
                }
            }
            return (int)Math.Round(total);
        }

        public static string Money(double millions)
        {
            if (millions >= 1000) return "€" + (millions / 1000).ToString("0.00") + "B";
            if (millions >= 100) return "€" + Math.Round(millions) + "M";
            if (millions < 1) return "€" + Math.Round(millions * 1000) + "K";
            return "€" + millions.ToString("0.0") + "M";
        }

        public static int ContractEnd(SaveGame save, Player player)
        {
            int end;
            if (save.Contracts.TryGetValue(player.Id, out end)) return end;
            end = player.Contract > 0 ? player.Contract : GeneratedContractEnd(save, player);
            save.Contracts[player.Id] = end;
            return end;
        }

        /// <summary>没有真实合同数据时的合理估计：年轻球员长约、老将一年一签、球星更长。</summary>
        public static int GeneratedContractEnd(SaveGame save, Player player)
        {
            int hash = Math.Abs(Hash("contract:" + player.Id));
            int age = player.Age;
            int years;
            if (age <= 20) years = 3 + hash % 3;
            else if (age <= 24) years = 2 + hash % 3;
            else if (age <= 28) years = 2 + hash % 2;
            else if (age <= 31) years = 1 + hash % 2;
            else years = 1;
            // 当打之年的球星通常拿到更长的合同；35 岁以上基本一年一签。
            if (age <= 29 && player.Overall >= 87 && years < 4 && hash % 100 < 40) years++;
            if (age >= 35) years = 1;
            return save.Season + years;
        }

        /// <summary>这名球员的合同是不是收录的真实数据。</summary>
        public static bool HasRealContract(Player player)
        {
            return player != null && player.Contract > 0;
        }

        public static int PotentialFor(SaveGame save, Player player)
        {
            int potential;
            if (save.Potential.TryGetValue(player.Id, out potential)) return potential;
            if (player.Age > 23) potential = player.Overall;
            else potential = Math.Min(95, player.Overall + Math.Max(3, (24 - player.Age) * 2 + Hash(player.Id + ":potential") % 7));
            save.Potential[player.Id] = potential;
            return potential;
        }

        /* ------------------------------------------------------------------ */
        /* 训练：体能恢复 / 比赛状态 / 伤病风险                                 */
        /* ------------------------------------------------------------------ */

        public static int TrainingRecovery(SaveGame save)
        {
            return TrainingRecovery(save.TrainingPlan);
        }

        /// <summary>一周训练给体能带来的恢复量：放假最多，高强度最少。</summary>
        public static int TrainingRecovery(string plan)
        {
            if (plan == "rest") return 20;
            if (plan == "recovery") return 16;
            if (plan == "intense") return 7;
            return 10;
        }

        /// <summary>一周训练对比赛状态的影响：只放假会生锈，高强度练得最锋利。</summary>
        public static int TrainingSharpness(string plan)
        {
            if (plan == "rest") return -8;
            if (plan == "recovery") return -3;
            if (plan == "intense") return 6;
            return 2;
        }

        /// <summary>一周训练里受伤的概率（每名球员）。</summary>
        public static double TrainingInjuryRisk(string plan)
        {
            if (plan == "intense") return 0.0012;
            if (plan == "balanced") return 0.0004;
            return 0.0;
        }

        public static string TrainingLabel(SaveGame save)
        {
            return TrainingLabel(save.TrainingPlan);
        }

        public static string TrainingLabel(string plan)
        {
            if (plan == "rest") return "放假（不训练）";
            if (plan == "recovery") return "恢复优先";
            if (plan == "intense") return "高强度训练";
            return "平衡训练";
        }

        public static string SetTrainingPlan(SaveGame save, string plan)
        {
            if (plan != "rest" && plan != "recovery" && plan != "balanced" && plan != "intense")
                return "无效的训练计划";
            save.TrainingPlan = plan;
            return "训练计划已切换为" + TrainingLabel(save);
        }

        public static int SharpnessFor(SaveGame save, Player player)
        {
            int sharpness;
            if (save != null && player != null && save.Sharpness.TryGetValue(player.Id, out sharpness)) return sharpness;
            return 60;
        }

        public static void SetSharpness(SaveGame save, Player player, int value)
        {
            if (save == null || player == null) return;
            save.Sharpness[player.Id] = Math.Max(5, Math.Min(100, value));
        }

        /// <summary>综合状态：体能占七成、比赛状态占三成，用于赛前选人。</summary>
        public static int Readiness(SaveGame save, Player player)
        {
            return (int)Math.Round(0.7 * FitnessFor(save, player) + 0.3 * SharpnessFor(save, player));
        }

        /// <summary>AI 的训练计划：赛程密集就恢复，有整周时间且阵容厚就上强度。</summary>
        public static string AiTrainingPlan(SaveGame save, Team team)
        {
            if (team == null) return "balanced";
            int rest = 7;
            if (save.Fixtures != null)
            {
                Fixture next = save.Fixtures
                    .Where(f => f.Involves(team.Id) && !f.Played).OrderBy(f => f.Round).FirstOrDefault();
                if (next != null) rest = SeasonCalendar.RestDays(save, team.Id, next.Date);
            }
            if (rest <= 3) return "recovery";
            double average = 0;
            double sharpness = 0;
            foreach (Player player in team.Players) { average += FitnessFor(save, player); sharpness += SharpnessFor(save, player); }
            int count = Math.Max(1, team.Players.Count);
            // 只有状态明显不足、体能又充足时才会加练，避免 AI 整个赛季把自己练废。
            if (rest >= 6 && sharpness / count < 70 && average / count > 80) return "intense";
            return "balanced";
        }

        /// <summary>每周训练结算：状态涨落、训练伤病。由 StartRound 在每轮开始前调用。</summary>
        public static void WeeklyTraining(World world, SaveGame save)
        {
            if (world == null || save == null) return;
            Rng rng = new Rng(Hash("train:" + save.Season + ":" + save.CurrentRound));
            foreach (Team team in world.Teams)
            {
                bool isUser = team.Id == save.TeamId;
                string plan = isUser ? save.TrainingPlan : AiTrainingPlan(save, team);
                int sharpnessDelta = TrainingSharpness(plan);
                double injuryRisk = TrainingInjuryRisk(plan);
                foreach (Player player in team.Players)
                {
                    SetSharpness(save, player, SharpnessFor(save, player) + sharpnessDelta);
                    if (injuryRisk <= 0) continue;
                    if (!Available(save, player, save.CurrentDate)) continue;
                    int fitness = FitnessFor(save, player);
                    double risk = injuryRisk * (1 + Math.Max(0, 100 - fitness) / 70.0);
                    if (rng.NextDouble() >= risk) continue;
                    int weeks = 1 + rng.Next(3);
                    ApplyInjury(save, player, weeks * 7, save.CurrentDate);
                    if (isUser)
                        AddMessage(save, "医疗室", "injury", player.Name + " 在训练中受伤",
                            TrainingLabel(plan) + "的训练强度让" + player.Name + "拉伤，预计缺阵约 " + weeks +
                            " 周，复出日期 " + InjuryUntilText(save, player.Id) + "。");
                }
            }
        }

        public static void UpdatePlayingTime(World world, SaveGame save)
        {
            foreach (Team team in world.Teams)
            {
                List<string> lineup;
                if (save.LastAppeared != null && save.LastAppeared.TryGetValue(team.Id, out lineup) &&
                    lineup != null && lineup.Count > 0)
                {
                    // 使用本场实际出场名单，替补登场者也能被统计到。
                }
                else
                {
                    lineup = MatchLineup(save, team,
                        team.Id == save.TeamId ? save.Tactics : Career.AiTactics(team, Hash("pt:" + team.Id + ":" + save.CurrentRound)));
                }
                if (team.Id == save.TeamId && (save.LastLineup == null || save.LastLineup.Count == 0))
                    save.LastLineup = new List<string>(lineup);

                foreach (Player player in team.Players)
                {
                    if (!Available(save, player)) continue;
                    bool started = lineup.Contains(player.Id);
                    if (started)
                    {
                        save.PlayerLastPlayed[player.Id] = save.CurrentRound;
                        save.MissedRounds[player.Id] = 0;
                        continue;
                    }
                    int missed;
                    save.MissedRounds.TryGetValue(player.Id, out missed);
                    missed++;
                    save.MissedRounds[player.Id] = missed;
                }                Relations.ProcessTeam(world, save, team, lineup, team.Id == save.TeamId);
            }
            Newsroom.Trim(save);
        }

        /// <summary>AI 和玩家共用的比赛阵容：剔除伤停、低体能球员，按体能+状态的自然轮换。</summary>
        public static List<string> MatchLineup(SaveGame save, Team team, Tactics tactics, string dateText = null)
        {
            List<Player> available = team.Players
                .Where(p => Available(save, p, dateText) && FitnessFor(save, p) >= 45)
                .ToList();
            if (available.Count < 11)
                available = team.Players.Where(p => Available(save, p, dateText))
                    .OrderByDescending(p => Readiness(save, p)).ThenByDescending(p => p.Overall).ToList();
            if (team.Id == save.TeamId && save.Lineup != null && save.Lineup.Count > 0)
            {
                // 首发按位置顺序保留；某个人伤停/体能不够时，只替换那个位置，
                // 并按位置适配挑选替补，避免出现两个门将或者中锋去踢中卫。
                string[] slots = Formations.Slots(tactics.Formation);
                List<string> chosen = new List<string>();
                HashSet<string> used = new HashSet<string>();
                for (int i = 0; i < slots.Length; i++)
                {
                    string id = i < save.Lineup.Count ? save.Lineup[i] : null;
                    Player player = id != null ? available.FirstOrDefault(p => p.Id == id) : null;
                    if (player != null && used.Add(id)) chosen.Add(id);
                    else chosen.Add("");
                }
                for (int i = 0; i < chosen.Count; i++)
                {
                    if (chosen[i] != "") continue;
                    Player best = available.Where(p => !used.Contains(p.Id))
                        .OrderByDescending(p => Readiness(save, p) * Positions.Fit(slots[i], p.Position))
                        .ThenByDescending(p => p.Overall).FirstOrDefault();
                    if (best == null) continue;
                    chosen[i] = best.Id;
                    used.Add(best.Id);
                }
                return chosen.Where(id => id != "").ToList();
            }

            Team copy = new Team();
            copy.Id = team.Id;
            copy.LeagueId = team.LeagueId;
            copy.Name = team.Name;
            copy.Short = team.Short;
            copy.City = team.City;
            copy.Stadium = team.Stadium;
            copy.Strength = team.Strength;
            copy.Color1 = team.Color1;
            copy.Color2 = team.Color2;
            copy.Players = available;
            return Engine.PickBestXI(copy, tactics).Select(p => p.Id).ToList();
        }

        public static void StartRound(World world, SaveGame save)
        {
            WeeklyTraining(world, save);
        }

        public static HashSet<string> SuspensionSnapshot(SaveGame save)
        {
            HashSet<string> ids = new HashSet<string>();
            if (save == null || save.Suspensions == null) return ids;
            foreach (KeyValuePair<string, int> pair in save.Suspensions)
                if (pair.Value > 0) ids.Add(pair.Key);
            return ids;
        }

        /// <summary>
        /// 本轮所有联赛比赛结算后，对赛前就在停赛名单里的球员扣 1 场；
        /// 本轮中新产生的红牌停赛不扣，保证至少缺席下一场。伤病改为按真实日期恢复，不再在这里扣减。
        /// </summary>
        public static void AgeRoundSuspensions(SaveGame save, HashSet<string> suspendedBefore)
        {
            if (save == null) return;
            if (suspendedBefore != null)
            {
                foreach (string id in suspendedBefore)
                {
                    int matches;
                    if (!save.Suspensions.TryGetValue(id, out matches) || matches <= 0) continue;
                    matches--;
                    if (matches <= 0) save.Suspensions.Remove(id); else save.Suspensions[id] = matches;
                }
            }
        }

        public static void ApplyMatchLoad(SaveGame save, Team team, List<string> lineup, MatchResultData result,
            string teamId, bool isUser, string matchDate = null)
        {
            if (team == null) return;
            if (save.LastAppeared == null) save.LastAppeared = new Dictionary<string, List<string>>();
            save.LastAppeared[teamId] = lineup != null ? new List<string>(lineup) : new List<string>();
            int recovery = isUser ? TrainingRecovery(save) : 10;
            int rest = string.IsNullOrEmpty(matchDate) ? 7 : SeasonCalendar.RestDays(save, teamId, matchDate);
            double factor = SeasonCalendar.RecoveryFactor(rest);
            int effectiveRecovery = (int)Math.Round(recovery * factor);
            if (lineup == null) lineup = new List<string>();
            foreach (Player player in team.Players)
            {
                bool starter = lineup.Contains(player.Id);
                bool alreadyInjured = IsInjuredOn(save, player.Id, matchDate);
                int before = FitnessFor(save, player);
                int fitness = before;
                if (alreadyInjured)
                {
                    // 伤员不随比赛/替补席恢复体能；复出时从伤愈上限开始逐步恢复。
                    continue;
                }
                if (starter)
                {
                    int cost = 8 + Math.Max(0, 100 - player.Attributes.Stamina) / 9 + Math.Max(0, 100 - fitness) / 35;
                    if (rest <= 3) cost += 2;
                    fitness = Math.Max(20, fitness - cost);
                    if (isUser)
                    {
                        int apps;
                        save.Appearances.TryGetValue(player.Id, out apps);
                        save.Appearances[player.Id] = apps + 1;
                        int seasonApps;
                        save.SeasonAppearances.TryGetValue(player.Id, out seasonApps);
                        save.SeasonAppearances[player.Id] = seasonApps + 1;
                    }
                }
                fitness = Math.Min(100, fitness + effectiveRecovery + (starter ? 0 : 4));
                save.Fitness[player.Id] = fitness;

                // 踢比赛能保持状态；只恢复不比赛的球员会慢慢生锈。
                SetSharpness(save, player, SharpnessFor(save, player) + (starter ? 2 : (lineup.Count > 0 ? 1 : 0)));

                // 带着低体能耗上场的球员容易受伤：这是轮换的直接代价。
                if (!starter || before >= 45) continue;
                int risk = before < 30 ? 8 : 3;
                if (Hash("exhaust:" + save.Season + ":" + save.CurrentRound + ":" + player.Id) % 100 >= risk) continue;
                int weeks = 1 + Hash("exhaust-weeks:" + player.Id + ":" + save.Season) % 3;
                ApplyInjury(save, player, weeks * 7, matchDate);
                if (isUser)
                    AddMessage(save, "医疗室", "injury", player.Name + " 因疲劳受伤",
                        player.Name + " 带着 " + before + " 的体能耗完整场，赛后检查需要休战约 " + weeks +
                        " 周，复出日期 " + InjuryUntilText(save, player.Id) + "。轮换不是可选项。");
            }

            foreach (MatchEvent ev in result.Events)
            {
                if (ev.TeamId != teamId || string.IsNullOrEmpty(ev.PlayerId)) continue;
                if (ev.Type == "injury")
                {
                    int weeks = 1 + Hash("injury:" + save.Season + ":" + save.CurrentRound + ":" + ev.PlayerId) % 3;
                    Player injured = team.Players.FirstOrDefault(p => p.Id == ev.PlayerId);
                    if (injured != null) ApplyInjury(save, injured, weeks * 7, matchDate);
                    if (isUser)
                    {
                        AddMessage(save, "医疗室", "injury", (injured != null ? injured.Name : "球员") + " 受伤",
                            "赛后检查确认需要休战约 " + weeks + " 周，复出日期 " +
                            (injured != null ? InjuryUntilText(save, injured.Id) : "") + "。");
                    }
                }
                else if (ev.Type == "red")
                {
                    save.Suspensions[ev.PlayerId] = Math.Max(1, save.Suspensions.ContainsKey(ev.PlayerId) ? save.Suspensions[ev.PlayerId] : 0);
                }
            }
        }

        public static int FitnessFor(SaveGame save, Player player)
        {
            int fitness;
            if (save != null && save.Fitness.TryGetValue(player.Id, out fitness)) return fitness;
            return 100;
        }

        public static bool Available(SaveGame save, Player player)
        {
            return Available(save, player, null);
        }

        public static bool Available(SaveGame save, Player player, string dateText)
        {
            if (save == null || player == null) return false;
            if (IsInjuredOn(save, player.Id, dateText)) return false;
            int weeks;
            if (save.Suspensions != null && save.Suspensions.TryGetValue(player.Id, out weeks) && weeks > 0) return false;
            return true;
        }

        public static string StatusLabel(SaveGame save, Player player)
        {
            return StatusLabel(save, player, null);
        }

        public static string StatusLabel(SaveGame save, Player player, string dateText)
        {
            if (player == null) return "可用";
            if (IsInjuredOn(save, player.Id, dateText))
            {
                int days = InjuryDaysLeft(save, player, dateText);
                return days > 0 ? "伤停 " + days + " 天" : "伤停中";
            }
            int weeks;
            if (save.Suspensions != null && save.Suspensions.TryGetValue(player.Id, out weeks) && weeks > 0)
                return "停赛 " + weeks + " 场";
            return "可用";
        }

        private static Player ClonePlayer(Player source, double factor)
        {
            Player copy = new Player();
            copy.Id = source.Id;
            copy.Name = source.Name;
            copy.Position = source.Position;
            copy.Age = source.Age;
            copy.TeamId = source.TeamId;
            copy.Attributes = new Attributes
            {
                Pace = ClampAttr((int)Math.Round(source.Attributes.Pace * factor)),
                Strength = ClampAttr((int)Math.Round(source.Attributes.Strength * factor)),
                Stamina = ClampAttr((int)Math.Round(source.Attributes.Stamina * factor)),
                Technique = ClampAttr((int)Math.Round(source.Attributes.Technique * factor)),
                Passing = ClampAttr((int)Math.Round(source.Attributes.Passing * factor)),
                Finishing = ClampAttr((int)Math.Round(source.Attributes.Finishing * factor)),
                Defending = ClampAttr((int)Math.Round(source.Attributes.Defending * factor)),
                Positioning = ClampAttr((int)Math.Round(source.Attributes.Positioning * factor)),
                Vision = ClampAttr((int)Math.Round(source.Attributes.Vision * factor)),
                Decisions = ClampAttr((int)Math.Round(source.Attributes.Decisions * factor))
            };
            copy.Overall = Math.Max(30, Math.Min(99, (int)Math.Round(source.Overall * factor)));
            return copy;
        }

        /// <summary>
        /// 给比赛用的球队副本：伤停排除，体能和比赛状态折算成属性，不修改世界数据。
        /// 体能是硬指标（掉到 50 以下明显跑不动），状态是软指标（长期只休息会生锈）。
        /// </summary>
        public static Team PrepareTeam(SaveGame save, Team team, string dateText = null)
        {
            if (team == null) return null;
            Team copy = new Team();
            copy.Id = team.Id;
            copy.LeagueId = team.LeagueId;
            copy.Name = team.Name;
            copy.Short = team.Short;
            copy.City = team.City;
            copy.Stadium = team.Stadium;
            copy.Strength = team.Strength;
            copy.Color1 = team.Color1;
            copy.Color2 = team.Color2;
            copy.Players = new List<Player>();
            foreach (Player player in team.Players)
                if (Available(save, player, dateText)) copy.Players.Add(player);

            if (copy.Players.Count < 11)
            {
                foreach (Player player in team.Players.OrderByDescending(p => p.Overall))
                    if (!copy.Players.Any(p => p.Id == player.Id)) copy.Players.Add(player);
            }

            List<Player> effective = new List<Player>();
            foreach (Player player in copy.Players)
            {
                double factor = ReadinessFactor(FitnessFor(save, player), SharpnessFor(save, player));
                if (save.Morale < 45) factor -= 0.025;
                if (save.Unhappy.Contains(player.Id)) factor -= 0.02;
                effective.Add(ClonePlayer(player, factor));
            }
            copy.Players = effective;
            return copy;
        }

        /// <summary>
        /// 体能 100 满值、60 开始吃力、30 只能硬撑；状态 100 是当打之年，30 以下明显生锈。
        /// 两个系数相乘：满状态 1.0，全队生锈时约 0.80。
        /// </summary>
        public static double ReadinessFactor(int fitness, int sharpness)
        {
            double fitnessFactor = fitness >= 60
                ? 0.85 + 0.15 * (fitness - 60) / 40.0
                : 0.62 + 0.23 * fitness / 60.0;
            double sharpnessFactor = 0.72 + 0.28 * sharpness / 100.0;
            return fitnessFactor * sharpnessFactor;
        }

        public static void AfterRound(World world, SaveGame save, MatchResultData result, Fixture fixture)
        {
            // 比赛负荷在 Career.ApplyResult 中按主客队统一结算，这里保留扩展点。
        }

        public static int MoraleFor(SaveGame save, Player player)
        {
            int morale;
            if (save.PlayerMorale.TryGetValue(player.Id, out morale)) return morale;
            return 60;
        }

        public static void SetMorale(SaveGame save, Player player, int value)
        {
            int morale = Math.Max(0, Math.Min(100, value));
            save.PlayerMorale[player.Id] = morale;
            if (morale < 35 && !save.Unhappy.Contains(player.Id)) save.Unhappy.Add(player.Id);
            else if (morale >= 45) save.Unhappy.Remove(player.Id);
        }

        /// <summary>只统计本队球员。save.Unhappy/TransferRequests 是全联赛共享列表，不能直接当本队人数用。</summary>
        public static int UnhappyCount(SaveGame save, Team team)
        {
            if (save == null || team == null || save.Unhappy == null || team.Players == null) return 0;
            int count = 0;
            foreach (Player player in team.Players)
                if (player != null && save.Unhappy.Contains(player.Id)) count++;
            return count;
        }

        public static int TransferRequestCount(SaveGame save, Team team)
        {
            if (save == null || team == null || save.TransferRequests == null || team.Players == null) return 0;
            int count = 0;
            foreach (Player player in team.Players)
                if (player != null && save.TransferRequests.Contains(player.Id)) count++;
            return count;
        }

        public static string ContractLabel(SaveGame save, Player player)
        {
            int years = ContractEnd(save, player) - save.Season;
            if (years <= 0) return "已到期";
            return years + " 年";
        }

        public static bool IsStar(Team team, Player player)
        {
            if (team == null) return false;
            return team.Players.OrderByDescending(p => PlayerValue(p)).Take(2).Any(p => p.Id == player.Id);
        }

        public static double AskingFor(World world, SaveGame save, Player player, out bool blocked)
        {
            Team origin = world.Team(player.TeamId);
            double basePrice = AskingPrice(player);
            blocked = false;
            if (origin == null) return basePrice;
            bool star = IsStar(origin, player);
            if (star && origin.Strength >= 85)
            {
                blocked = true;
                return Math.Round(basePrice * 1.6 * 10) / 10.0;
            }
            if (star) return Math.Round(basePrice * 1.4 * 10) / 10.0;
            return basePrice;
        }

        public static string InterestOf(Player player, int clubStrength)
        {
            int delta = player.Overall - clubStrength;
            if (delta > 8) return "refuse";
            if (delta > 4) return "hesitant";
            return "willing";
        }

        public static double DemandedWage(Player player, string interest)
        {
            double wage = PlayerWage(player);
            return interest == "hesitant" ? Math.Round(wage * 1.35 * 10) / 10.0 : wage;
        }

        /* ------------------------------------------------------------------ */
        /* 初始化 / 世界同步 / 赛季                                            */
        /* ------------------------------------------------------------------ */

        public static void InitializeCareer(World world, SaveGame save, bool newCareer = false)
        {
            Relations.EnsureCaptain(save, world.Team(save.TeamId));
            if (save.Contracts.Count == 0)
            {
                foreach (Team team in world.Teams)
                    foreach (Player player in team.Players)
                        ContractEnd(save, player);
            }
            if (save.PlayerMorale.Count == 0)
            {
                foreach (Team team in world.Teams)
                    foreach (Player player in team.Players)
                        save.PlayerMorale[player.Id] = 60;
            }
            if (save.FormResults == null) save.FormResults = new List<ResultRecord>();
            if (save.InjuryStart == null) save.InjuryStart = new Dictionary<string, string>();
            if (save.InjuryUntil == null) save.InjuryUntil = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(save.CurrentDate)) save.CurrentDate = save.StartDate;
            foreach (Team team in world.Teams)
                foreach (Player player in team.Players)
                    if (!save.Fitness.ContainsKey(player.Id)) save.Fitness[player.Id] = 100;
            if (save.ReleaseClauses.Count == 0)
            {
                foreach (Team team in world.Teams)
                    foreach (Player player in team.Players)
                        if (Hash("clause:" + player.Id) % 100 < 38)
                            save.ReleaseClauses[player.Id] = Math.Round(PlayerValue(player) * 1.55 * 10) / 10.0;
            }
            foreach (Team team in world.Teams)
            {
                if (!save.AiBudgets.ContainsKey(team.Id)) save.AiBudgets[team.Id] = FinanceBudget(team);
                if (!save.AiWageBudgets.ContainsKey(team.Id)) save.AiWageBudgets[team.Id] = WageAllowance(team.Strength) * 3;
                foreach (Player player in team.Players)
                    if (!save.Contracts.ContainsKey(player.Id))
                        save.Contracts[player.Id] = save.Season + 2 + Math.Abs(Hash("contract:" + player.Id)) % 3;
            }
            EnsureAiSponsors(world, save);
            // 读档不能再次补发 AI 青训；只有新开档/新赛季才生成。
            if (newCareer) GenerateAiYouth(world, save);
            if (save.Potential.Count == 0)
            {
                foreach (Team team in world.Teams)
                    foreach (Player player in team.Players)
                        PotentialFor(save, player);
            }
            Team userTeam = world.Team(save.TeamId);
            if (save.WageBudget <= 0)
                save.WageBudget = WageBill(userTeam) + WageAllowance(userTeam != null ? userTeam.Strength : 70);
            if (newCareer && save.Youth.Count == 0 && userTeam != null)
                save.Youth.AddRange(GenerateYouth(save, userTeam, 3));
            EnsureScoutCandidates(save);
            if (save.Messages.Count == 0)
            {
                AddMessage(save, "董事会", "board", "欢迎来到俱乐部",
                    "董事会欢迎你的到来。赛季目标：" + save.Objective + "。你可以在办公室与董事会、球员和球迷沟通。");
                AddMessage(save, "青训主管", "youth", "青训营已经就绪",
                    "青训营里已经有 " + save.Youth.Count + " 名年轻人。表现好的球员可以提拔进一线队。");
            }
            ApplyWorld(world, save);
        }

        public static void ApplyWorld(World world, SaveGame save)
        {
            if (save == null) return;
            HashSet<string> outIds = new HashSet<string>(save.TransfersOut);
            foreach (Team team in world.Teams)
            {
                team.Players.RemoveAll(p => outIds.Contains(p.Id));
                List<Player> additions;
                if (save.WorldAdditions.TryGetValue(team.Id, out additions))
                {
                    foreach (Player player in additions)
                    {
                        if (team.Players.Any(p => p.Id == player.Id)) continue;
                        player.TeamId = team.Id;
                        team.Players.Add(player);
                    }
                }
            }
            Team userTeam = world.Team(save.TeamId);
            if (userTeam != null)
            {
                foreach (Player player in save.TransfersIn)
                {
                    if (userTeam.Players.Any(p => p.Id == player.Id)) continue;
                    player.TeamId = userTeam.Id;
                    userTeam.Players.Add(player);
                }
            }
            foreach (List<Player> list in save.WorldAdditions.Values)
            {
                foreach (Player player in list)
                {
                    if (string.IsNullOrEmpty(player.TeamId)) player.TeamId = "free-agent";
                }
            }
            foreach (KeyValuePair<string, string> move in save.TeamLeagueOverrides)
            {
                Team moved = world.Team(move.Key);
                if (moved != null) moved.LeagueId = move.Value;
            }
            world.Index();
            foreach (KeyValuePair<string, Attributes> edit in save.PlayerEdits)
            {
                Player player = world.Player(edit.Key);
                if (player == null) continue;
                player.Attributes = edit.Value;
                int overall;
                if (save.PlayerOverall.TryGetValue(edit.Key, out overall)) player.Overall = overall;
            }
            foreach (AiTransfer transfer in save.AiTransfers)
            {
                Player player = world.Player(transfer.PlayerId);
                // 重放历史 AI 转会时必须还在原卖方；玩家后来买走/卖走的人不能被旧记录搬回去。
                if (player == null || player.TeamId == save.TeamId || player.TeamId != transfer.FromId) continue;
                Team from = world.Team(transfer.FromId);
                Team to = world.Team(transfer.ToId);
                if (from == null || to == null || !from.Players.Any(p => p.Id == player.Id)) continue;
                from.Players.RemoveAll(p => p.Id == player.Id);
                to.Players.Add(player);
                player.TeamId = to.Id;
            }
        }

        public static void ProcessSeasonEnd(World world, SaveGame save)
        {
            LeagueLife.EvaluateSeason(world, save);
            SettleSponsor(world, save);
            SettleAiSponsors(world, save);
            ProcessLoans(world, save);
            Team userTeam = world.Team(save.TeamId);
            if (userTeam == null) return;
            foreach (Team team in world.Teams)
                DevelopPlayers(world, save, team, team.Id == save.TeamId);
            DevelopAiYouth(world, save);
            List<Player> expiring = userTeam.Players
                .Where(p => ContractEnd(save, p) <= save.Season)
                .OrderBy(p => p.Overall).ToList();
            foreach (Player player in expiring)
            {
                if (userTeam.Players.Count <= MinSquad)
                {
                    save.Contracts[player.Id] = save.Season + 2;
                    AddMessage(save, "董事会", "board", "自动续约",
                        "阵容人数偏低，董事会为 " + player.Name + " 自动续约 2 年，避免新赛季人手不足。");
                    continue;
                }
                userTeam.Players.RemoveAll(p => p.Id == player.Id);
                save.TransfersIn.RemoveAll(p => p.Id == player.Id);
                RemoveFromAdditions(save, player.Id);
                if (!save.TransfersOut.Contains(player.Id)) save.TransfersOut.Add(player.Id);
                if (!save.FreeAgents.Any(p => p.Id == player.Id))
                {
                    player.TeamId = "free-agent";
                    save.FreeAgents.Add(player);
                }
                AddMessage(save, "合同到期", "contract", player.Name + " 合同到期离队",
                    player.Name + " 没有在合同到期前续约，已经离开俱乐部。你可以在自由球员市场重新签下他。");
            }
            Rng rng = new Rng(Hash("free-agents:" + save.Season));
            List<Team> clubs = world.TeamsByLeague[save.LeagueId]
                .Where(t => t.Id != save.TeamId && t.Players.Count > 20).ToList();
            for (int i = 0; i < 4 && clubs.Count > 0; i++)
            {
                Team club = clubs[rng.Next(clubs.Count)];
                List<Player> candidates = club.Players.Where(p => p.Overall < 82).OrderByDescending(p => p.Age).ToList();
                if (candidates.Count == 0) { clubs.Remove(club); continue; }
                Player released = candidates[rng.Next(Math.Min(3, candidates.Count))];
                club.Players.RemoveAll(p => p.Id == released.Id);
                RemoveFromAdditions(save, released.Id);
                if (!save.TransfersOut.Contains(released.Id)) save.TransfersOut.Add(released.Id);
                if (!save.FreeAgents.Any(p => p.Id == released.Id))
                {
                    released.TeamId = "free-agent";
                    save.FreeAgents.Add(released);
                }
            }
            if (save.FreeAgents.Count > 30) save.FreeAgents.RemoveRange(30, save.FreeAgents.Count - 30);
        }

        public static void EnsureAiSponsors(World world, SaveGame save)
        {
            Rng rng = new Rng(Hash("ai-sponsors:" + save.Season));
            string[] names = { "城市银行", "远航航空", "疾风运动", "北辰能源", "海港集团", "大陆电信" };
            foreach (Team team in world.Teams)
            {
                if (team.Id == save.TeamId || save.AiSponsors.ContainsKey(team.Id)) continue;
                SponsorOffer offer = new SponsorOffer();
                offer.Id = "ai-sponsor:" + team.Id + ":" + save.Season;
                offer.Name = names[rng.Next(names.Length)];
                offer.Fixed = 6 + team.Strength / 8 + rng.Next(5);
                offer.Condition = "赛季结束进入前 " + Math.Max(4, team.Strength / 5) + " 名";
                offer.TargetRank = Math.Max(4, Math.Min(16, 18 - (team.Strength - 60) / 4));
                offer.Bonus = 6 + rng.Next(10);
                offer.Penalty = 0;
                offer.Description = "AI 俱乐部的商业合同";
                save.AiSponsors[team.Id] = offer;
                int budget;
                save.AiBudgets.TryGetValue(team.Id, out budget);
                save.AiBudgets[team.Id] = budget + offer.Fixed;
            }
        }

        public static void SettleAiSponsors(World world, SaveGame save)
        {
            foreach (KeyValuePair<string, SponsorOffer> pair in save.AiSponsors)
            {
                Team team = world.Team(pair.Key);
                if (team == null) continue;
                int rank = AiRank(world, save, team);
                int delta = rank <= pair.Value.TargetRank ? pair.Value.Bonus : -Math.Min(pair.Value.Bonus, 4);
                int budget;
                save.AiBudgets.TryGetValue(team.Id, out budget);
                save.AiBudgets[team.Id] = Math.Max(0, budget + delta);
            }
            save.AiSponsors.Clear();
        }

        public static void DevelopAiYouth(World world, SaveGame save)
        {
            foreach (Team team in world.Teams)
            {
                if (team.Id == save.TeamId) continue;
                List<Player> youth;
                if (!save.AiYouth.TryGetValue(team.Id, out youth)) continue;
                Rng rng = new Rng(Hash("ai-youth-growth:" + team.Id + ":" + save.Season));
                foreach (Player player in youth)
                {
                    if (player.Overall < 90 && rng.NextDouble() < 0.55)
                    {
                        player.Overall++;
                        if (player.Attributes != null)
                            player.Attributes.Passing = ClampAttr(player.Attributes.Passing + 1);
                    }
                }
                Player best = youth.OrderByDescending(p => p.Overall).FirstOrDefault();
                if (best != null && best.Overall >= team.Strength - 8 && team.Players.Count < MaxSquad)
                {
                    youth.Remove(best);
                    best.TeamId = team.Id;
                    team.Players.Add(best);
                    save.Contracts[best.Id] = save.Season + 3;
                    save.Fitness[best.Id] = 100;
                    List<Player> additions;
                    if (!save.WorldAdditions.TryGetValue(team.Id, out additions))
                    {
                        additions = new List<Player>();
                        save.WorldAdditions[team.Id] = additions;
                    }
                    additions.Add(best);
                    if (team.Strength >= 76)
                    {
                        NewsArticle youthNews = new NewsArticle();
                        youthNews.Id = "youth:" + save.Season + ":" + save.CurrentRound + ":" + team.Id + ":" + best.Id + ":" + save.NewsArticles.Count;
                        youthNews.Source = "青训";
                        youthNews.Title = team.Short + " 青训小将 " + best.Name + " 升入一线队";
                        youthNews.Body = best.Name + " 在青年队表现出色，教练组决定将他提拔到一线队。";
                        youthNews.Deck = "青训提拔";
                        youthNews.Byline = "青训主管";
                        youthNews.Category = "青训";
                        youthNews.Tone = "win";
                        youthNews.ClubId = team.Id;
                        youthNews.Competition = "俱乐部";
                        youthNews.FixtureKey = "";
                        youthNews.Season = save.Season;
                        youthNews.Paragraphs = new List<string> { youthNews.Body };
                        youthNews.Round = save.CurrentRound;
                        youthNews.Date = Career.RoundDate(save, save.CurrentRound).ToString("yyyy-MM-dd");
                        save.NewsArticles.Insert(0, youthNews);
                    }
                }
            }
        }

        public static void GenerateAiYouth(World world, SaveGame save)
        {
            foreach (Team team in world.Teams)
            {
                if (team.Id == save.TeamId) continue;
                List<Player> list;
                if (!save.AiYouth.TryGetValue(team.Id, out list))
                {
                    list = new List<Player>();
                    save.AiYouth[team.Id] = list;
                }
                if (list.Count >= 5) continue;
                List<Player> fresh = GenerateYouth(save, team, 1);
                foreach (Player player in fresh)
                {
                    player.TeamId = "";
                    save.Fitness[player.Id] = 100;
                    list.Add(player);
                }
            }
        }

        public static int AiRank(World world, SaveGame save, Team team)
        {
            if (team.LeagueId == save.LeagueId)
            {
                List<TableRow> table = Engine.BuildTable(world, save);
                for (int i = 0; i < table.Count; i++) if (table[i].TeamId == team.Id) return i + 1;
            }
            List<Team> peers = world.TeamsByLeague[team.LeagueId].OrderByDescending(t => t.Strength).ToList();
            return peers.FindIndex(t => t.Id == team.Id) + 1;
        }

        private static void DevelopPlayers(World world, SaveGame save, Team team, bool isUser)
        {
            foreach (Player player in team.Players)
            {
                if (player.Age > 23) continue;
                int potential = PotentialFor(save, player);
                if (player.Overall >= potential) continue;
                int apps;
                save.Appearances.TryGetValue(player.Id, out apps);
                Rng rng = new Rng(Hash("growth:" + player.Id + ":" + save.Season));
                double chance = (isUser ? 0.28 : 0.16) + (potential - player.Overall) * 0.035 + Math.Min(16, apps) * 0.012;
                if (isUser)
                {
                    if (save.TrainingPlan == "intense") chance += 0.06;
                    else if (save.TrainingPlan == "balanced") chance += 0.02;
                    else if (save.TrainingPlan == "recovery") chance -= 0.02;
                    else if (save.TrainingPlan == "rest") chance -= 0.06;
                    chance += LeagueLife.GrowthBonus(save);
                    chance = Math.Max(0.02, Math.Min(0.9, chance));
                }
                if (rng.NextDouble() > chance) continue;
                Attributes attrs = new Attributes
                {
                    Pace = player.Attributes.Pace, Strength = player.Attributes.Strength,
                    Stamina = player.Attributes.Stamina, Technique = player.Attributes.Technique,
                    Passing = player.Attributes.Passing, Finishing = player.Attributes.Finishing,
                    Defending = player.Attributes.Defending, Positioning = player.Attributes.Positioning,
                    Vision = player.Attributes.Vision, Decisions = player.Attributes.Decisions
                };
                string[] keys = { "pace", "technique", "passing", "finishing", "defending", "positioning", "vision", "decisions" };
                for (int i = 0; i < 2; i++)
                {
                    switch (keys[rng.Next(keys.Length)])
                    {
                        case "pace": attrs.Pace = ClampAttr(attrs.Pace + 1); break;
                        case "technique": attrs.Technique = ClampAttr(attrs.Technique + 1); break;
                        case "passing": attrs.Passing = ClampAttr(attrs.Passing + 1); break;
                        case "finishing": attrs.Finishing = ClampAttr(attrs.Finishing + 1); break;
                        case "defending": attrs.Defending = ClampAttr(attrs.Defending + 1); break;
                        case "positioning": attrs.Positioning = ClampAttr(attrs.Positioning + 1); break;
                        case "vision": attrs.Vision = ClampAttr(attrs.Vision + 1); break;
                        case "decisions": attrs.Decisions = ClampAttr(attrs.Decisions + 1); break;
                    }
                }
                player.Attributes = attrs;
                player.Overall = Math.Min(potential, player.Overall + 1);
                save.PlayerEdits[player.Id] = attrs;
                save.PlayerOverall[player.Id] = player.Overall;
                if (isUser)
                    AddMessage(save, "青训教练", "growth", player.Name + " 取得进步",
                        player.Name + " 本赛季出场 " + apps + " 次，能力提升到 " + player.Overall + "，潜力 " + potential + "。");
            }
        }

        public static void OnNewSeason(World world, SaveGame save)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return;
            save.BudgetRequestUsedSeason = 0;
            save.WageRequestUsedSeason = 0;
            save.FanDayRound = -99;
            save.GateRevenue = 0;
            save.PromisedPlayerId = "";
            save.PromiseRound = -1;
            save.Negotiations.Clear();
            save.Injuries.Clear();
            save.InjuryStart.Clear();
            save.InjuryUntil.Clear();
            save.Suspensions.Clear();
            foreach (Player player in team.Players) save.Fitness[player.Id] = 100;
            save.Youth.AddRange(GenerateYouth(save, team, 3));
            if (save.Youth.Count > 9) save.Youth.RemoveRange(9, save.Youth.Count - 9);
            foreach (Scout scout in save.Scouts) scout.AssignmentRounds = 0;
            EnsureScoutCandidates(save);
            save.WageBudget = Math.Max(save.WageBudget, WageBill(team, save) + WageAllowance(team.Strength));
            foreach (Team club in world.Teams)
            {
                if (club.Id == save.TeamId) continue;
                int aiBudget;
                save.AiBudgets.TryGetValue(club.Id, out aiBudget);
                save.AiBudgets[club.Id] = aiBudget + 20 + Math.Max(0, club.Strength - 60) / 2;
                int aiWage;
                save.AiWageBudgets.TryGetValue(club.Id, out aiWage);
                save.AiWageBudgets[club.Id] = Math.Max(aiWage, WageAllowance(club.Strength) * 3 + 10);
            }
            EnsureAiSponsors(world, save);
            GenerateAiYouth(world, save);
            AddMessage(save, "青训主管", "youth", "新一届青训球员报到",
                "青训营新来了 3 名年轻人。当前青训等级 Lv." + save.YouthLevel + "，他们会在青年队等待机会。");
        }

        /* ------------------------------------------------------------------ */
        /* 转会市场                                                            */
        /* ------------------------------------------------------------------ */

        public class LoanOutcome
        {
            public string Status;
            public double Fee;
            public double WageShare;
            public double BuyOption;
            public string Message;
        }

        public static bool CanLoan(Player player)
        {
            return player.Age <= 24 && player.Overall <= 82;
        }

        /// <summary>球员是否正租借效力于玩家球队；这种情况下不能出售或续约。</summary>
        public static bool IsLoanedToUser(SaveGame save, Player player)
        {
            if (save == null || player == null || save.Loans == null) return false;
            return save.Loans.Any(l => l.PlayerId == player.Id && l.LoanTeamId == save.TeamId);
        }

        public static double RequiredLoanFee(Player player, double wageShare, double buyOption = 0)
        {
            double baseFee = PlayerValue(player) * 0.15;
            double weight = 1 + Math.Max(0, player.Overall - 72) * 0.02;
            double sharePremium = wageShare < 0.75 ? 1.12 : 1.0;
            double optionPremium = 1;
            if (buyOption > 0)
            {
                double fair = PlayerValue(player) * 1.25;
                optionPremium = 1 + Math.Max(0, (fair - buyOption) / Math.Max(1, fair)) * 0.35;
            }
            return Math.Round(baseFee * weight * sharePremium * optionPremium * 10) / 10.0;
        }

        public static LoanOutcome MakeLoanOffer(World world, SaveGame save, Player player, double fee, double wageShare, double buyOption = 0)
        {
            LoanOutcome outcome = new LoanOutcome();
            outcome.Fee = fee;
            outcome.WageShare = wageShare;
            outcome.BuyOption = buyOption;
            Team team = world.Team(save.TeamId);
            if (team == null) { outcome.Status = "error"; outcome.Message = "找不到球队"; return outcome; }
            if (!TransferWindowOpen(save)) { outcome.Status = "error"; outcome.Message = "转会窗已关闭"; return outcome; }
            if (player.TeamId == save.TeamId) { outcome.Status = "error"; outcome.Message = "他已经在你队里"; return outcome; }
            if (!CanLoan(player)) { outcome.Status = "error"; outcome.Message = "对方只愿意出售，不出租"; return outcome; }
            if (team.Players.Count >= MaxSquad) { outcome.Status = "error"; outcome.Message = "阵容已满（26 人）"; return outcome; }
            if (InterestOf(player, team.Strength) == "refuse") { outcome.Status = "error"; outcome.Message = player.Name + " 无意加盟"; return outcome; }
            bool blocked;
            AskingFor(world, save, player, out blocked);
            if (blocked) { outcome.Status = "error"; outcome.Message = player.Name + " 是对方的非卖品"; return outcome; }
            double wage = PlayerWage(player) * wageShare;
            if (WageBill(team, save) + wage > save.WageBudget)
            {
                outcome.Status = "error"; outcome.Message = "工资空间不足"; return outcome;
            }
            if (save.Budget < fee) { outcome.Status = "error"; outcome.Message = "租借预算不足"; return outcome; }

            double required = RequiredLoanFee(player, wageShare, buyOption);
            if (fee >= required)
            {
                CompleteLoanIn(world, save, player, fee, wageShare, buyOption);
                outcome.Status = "accept";
                outcome.Message = "已租借 " + player.Name + "，租借费 " + Money(fee) + "，赛季末归队";
                return outcome;
            }
            if (fee >= required * 0.78)
            {
                outcome.Status = "counter";
                outcome.Fee = required;
                outcome.Message = "对方要求租借费 " + Money(required) + "（承担 " + (int)(wageShare * 100) + "% 工资" +
                    (buyOption > 0 ? "，买断 " + Money(buyOption) : "") + "）";
                return outcome;
            }
            outcome.Status = "reject";
            outcome.Message = "对方拒绝了租借报价";
            return outcome;
        }

        private static void CompleteLoanIn(World world, SaveGame save, Player player, double fee, double wageShare, double buyOption)
        {
            Team parent = world.Team(player.TeamId);
            Team team = world.Team(save.TeamId);
            RemoveFromAdditions(save, player.Id);
            if (parent != null) parent.Players.RemoveAll(p => p.Id == player.Id);
            if (!save.TransfersOut.Contains(player.Id)) save.TransfersOut.Add(player.Id);
            if (!save.TransfersIn.Any(p => p.Id == player.Id))
            {
                player.TeamId = save.TeamId;
                save.TransfersIn.Add(player);
            }
            if (!team.Players.Any(p => p.Id == player.Id))
            {
                player.TeamId = team.Id;
                team.Players.Add(player);
            }
            save.Budget = (int)Math.Round(save.Budget - fee);
            save.Loans.Add(new LoanRecord
            {
                PlayerId = player.Id,
                PlayerName = player.Name,
                ParentTeamId = parent != null ? parent.Id : "",
                LoanTeamId = save.TeamId,
                Fee = fee,
                WageShare = wageShare,
                BuyOption = buyOption,
                StartSeason = save.Season,
                EndSeason = save.Season,
                WasPurchased = false
            });
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = true,
                PlayerName = player.Name, Club = (parent != null ? parent.Short : "原俱乐部") + "（租借）",
                Fee = fee, Kind = "loan"
            });
            AddMessage(save, "租借完成", "transfer", "租借签下 " + player.Name,
                "从 " + (parent != null ? parent.Name : "原俱乐部") + " 租借 " + player.Name + "，租借费 " + Money(fee) + "，赛季末自动归队。");
            world.Index();
        }

        public static string LoanOutPlayer(World world, SaveGame save, Player player)
        {
            Team team = world.Team(save.TeamId);
            if (player == null || team == null || !team.Players.Any(p => p.Id == player.Id)) return "他不在你的阵容里";
            if (IsLoanedToUser(save, player)) return "租入球员不能再外租";
            if (!TransferWindowOpen(save)) return "转会窗已关闭";
            if (!CanLoan(player)) return "只有 24 岁以下、能力 82 以下的球员适合外租";
            if (team.Players.Count <= MinSquad) return "阵容不能少于 16 人";
            Team buyer = PickBuyer(world, save, player);
            if (buyer == null) return "没有俱乐部愿意接手";
            double fee = Math.Round(PlayerValue(player) * 0.15 * 10) / 10.0;
            bool wasPurchased = save.TransfersIn.Any(p => p.Id == player.Id);
            team.Players.RemoveAll(p => p.Id == player.Id);
            save.TransfersIn.RemoveAll(p => p.Id == player.Id);
            RemoveFromAdditions(save, player.Id);
            if (!save.TransfersOut.Contains(player.Id)) save.TransfersOut.Add(player.Id);
            List<Player> additions;
            if (!save.WorldAdditions.TryGetValue(buyer.Id, out additions))
            {
                additions = new List<Player>();
                save.WorldAdditions[buyer.Id] = additions;
            }
            player.TeamId = buyer.Id;
            additions.Add(player);
            save.Lineup.Remove(player.Id);
            save.Loans.Add(new LoanRecord
            {
                PlayerId = player.Id,
                PlayerName = player.Name,
                ParentTeamId = save.TeamId,
                LoanTeamId = buyer.Id,
                Fee = fee,
                WageShare = 0,
                BuyOption = 0,
                StartSeason = save.Season,
                EndSeason = save.Season,
                WasPurchased = wasPurchased
            });
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = false,
                PlayerName = player.Name, Club = buyer.Short + "（外租）", Fee = fee, Kind = "loan-out"
            });
            AddMessage(save, "外租完成", "transfer", player.Name + " 外租至 " + buyer.Name,
                player.Name + " 将以租借身份效力 " + buyer.Name + " 到赛季结束，之后归队。");
            world.Index();
            return "已外租 " + player.Name + " 至 " + buyer.Name + "，赛季末归队";
        }

        public static string ExerciseBuyOption(World world, SaveGame save, Player player)
        {
            LoanRecord loan = save.Loans.FirstOrDefault(l => l.PlayerId == player.Id && l.LoanTeamId == save.TeamId);
            if (loan == null || loan.BuyOption <= 0) return "这名球员没有买断条款";
            if (save.Budget < loan.BuyOption) return "买断需要 " + Money(loan.BuyOption);
            save.Budget = (int)Math.Round(save.Budget - loan.BuyOption);
            save.Loans.Remove(loan);
            save.Contracts[player.Id] = save.Season + 3;
            save.Wages[player.Id] = PlayerWage(save, player);
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = true,
                PlayerName = player.Name, Club = "租借买断", Fee = loan.BuyOption, Kind = "buy-option"
            });
            AddMessage(save, "转会完成", "transfer", "买断 " + player.Name,
                "执行租借合同中的买断条款，支付 " + Money(loan.BuyOption) + "，球员正式加盟。");
            world.Index();
            return "已买断 " + player.Name + "：" + Money(loan.BuyOption);
        }

        public static void ProcessLoans(World world, SaveGame save)
        {
            if (save.Loans.Count == 0) return;
            List<LoanRecord> returning = new List<LoanRecord>(save.Loans);
            foreach (LoanRecord loan in returning)
            {
                Player player = world.Player(loan.PlayerId);
                if (player == null) player = save.TransfersIn.FirstOrDefault(p => p.Id == loan.PlayerId);
                if (player == null) player = save.WorldAdditions.Values.SelectMany(list => list).FirstOrDefault(p => p.Id == loan.PlayerId);
                if (player == null) { save.Loans.Remove(loan); continue; }

                if (loan.LoanTeamId == save.TeamId)
                {
                    Team team = world.Team(save.TeamId);
                    // 球员已经不在队里（旧存档或异常操作）：只清理租借记录，不能从别人阵容里移除。
                    if (team == null || (!team.Players.Any(p => p.Id == player.Id) &&
                        !save.TransfersIn.Any(p => p.Id == player.Id)))
                    {
                        save.Loans.Remove(loan);
                        continue;
                    }
                    if (team != null) team.Players.RemoveAll(p => p.Id == player.Id);
                    save.TransfersIn.RemoveAll(p => p.Id == player.Id);
                    save.TransfersOut.Remove(loan.PlayerId);
                    Team parent = world.Team(loan.ParentTeamId);
                    if (parent != null && !parent.Players.Any(p => p.Id == player.Id))
                    {
                        player.TeamId = parent.Id;
                        parent.Players.Add(player);
                    }
                    AddMessage(save, "租借归队", "transfer", loan.PlayerName + " 租借结束",
                        loan.PlayerName + " 已返回 " + (parent != null ? parent.Name : "原俱乐部") + "。");
                }
                else if (loan.ParentTeamId == save.TeamId)
                {
                    List<Player> additions;
                    if (save.WorldAdditions.TryGetValue(loan.LoanTeamId, out additions))
                        additions.RemoveAll(p => p.Id == player.Id);
                    save.TransfersOut.Remove(loan.PlayerId);
                    Team team = world.Team(save.TeamId);
                    if (team != null)
                    {
                        player.TeamId = team.Id;
                        if (!team.Players.Any(p => p.Id == player.Id)) team.Players.Add(player);
                    }
                    if (loan.WasPurchased && !save.TransfersIn.Any(p => p.Id == player.Id)) save.TransfersIn.Add(player);
                    AddMessage(save, "租借归队", "transfer", loan.PlayerName + " 归队",
                        loan.PlayerName + " 结束外租，回到你的阵容。");
                }
                save.Loans.Remove(loan);
            }
            world.Index();
        }

        public static SaleOffer CreateSaleOffer(World world, SaveGame save, Player player)
        {
            if (!TransferWindowOpen(save)) return null;
            Team team = world.Team(save.TeamId);
            if (team == null || team.Players.Count <= MinSquad) return null;
            if (player == null || !team.Players.Any(p => p.Id == player.Id)) return null;
            if (IsLoanedToUser(save, player)) return null;
            Team buyer = PickBuyer(world, save, player);
            if (buyer == null) return null;
            Rng rng = new Rng(Hash("sale:" + player.Id + ":" + save.Season + ":" + save.CurrentRound));
            double selling = SellingPrice(player);
            double fee = Math.Round(selling * (0.82 + rng.NextDouble() * 0.12) * 10) / 10.0;
            double max = Math.Round(selling * (0.98 + rng.NextDouble() * 0.1) * 10) / 10.0;
            return new SaleOffer
            {
                PlayerId = player.Id,
                BuyerId = buyer.Id,
                Fee = fee,
                MaxFee = max,
                Round = save.CurrentRound
            };
        }

        public static string AcceptSale(World world, SaveGame save, SaleOffer offer)
        {
            if (offer == null) return "没有可接受的报价";
            if (offer.Dead) return "这份报价已经失效";
            if (!TransferWindowOpen(save)) return "转会窗已关闭";
            Team team = world.Team(save.TeamId);
            if (team == null) return "找不到球队";
            if (team.Players.Count <= MinSquad) return "阵容不能少于 16 人";
            Player player = team.Players.FirstOrDefault(p => p.Id == offer.PlayerId);
            if (player == null) return "球员已经不在阵容里";
            if (IsLoanedToUser(save, player)) return "租入球员不能出售";
            Team buyer = world.Team(offer.BuyerId);
            if (buyer == null) return "找不到买方俱乐部";
            team.Players.RemoveAll(p => p.Id == player.Id);
            save.Lineup.Remove(player.Id);
            RemoveFromAdditions(save, player.Id);
            save.TransfersIn.RemoveAll(p => p.Id == player.Id);
            if (!save.TransfersOut.Contains(player.Id)) save.TransfersOut.Add(player.Id);
            List<Player> additions;
            if (!save.WorldAdditions.TryGetValue(buyer.Id, out additions))
            {
                additions = new List<Player>();
                save.WorldAdditions[buyer.Id] = additions;
            }
            player.TeamId = buyer.Id;
            additions.Add(player);
            double saleAgent = AgentFee(offer.Fee);
            save.Budget = (int)Math.Round(save.Budget + offer.Fee - saleAgent);
            save.TransferIncome += (int)Math.Round(offer.Fee);
            save.AgentFees += (int)Math.Round(saleAgent);
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = false,
                PlayerName = player.Name, Club = buyer.Short, Fee = offer.Fee, Kind = "sell"
            });
            AddMessage(save, "转会完成", "transfer", "出售 " + player.Name,
                player.Name + " 加盟 " + buyer.Name + "，转会费 " + Money(offer.Fee) + "。双方俱乐部已达成一致。");
            world.Index();
            return "已出售 " + player.Name + " 至 " + buyer.Name + "：" + Money(offer.Fee);
        }

        public static string CounterSale(World world, SaveGame save, SaleOffer offer)
        {
            if (offer == null || offer.Dead) return "这份报价已经失效";
            double ask = Math.Round(offer.Fee * 1.1 * 10) / 10.0;
            if (ask <= offer.MaxFee)
            {
                offer.Fee = ask;
                return AcceptSale(world, save, offer);
            }
            offer.Dead = true;
            return "对方认为要价过高，撤回了报价";
        }

        public static bool TransferWindowOpen(SaveGame save)
        {
            DateTime date = Career.RoundDate(save, Math.Max(1, save.CurrentRound + 1));
            return (date.Month == 7 || date.Month == 8 || (date.Month == 9 && date.Day <= 1)) || date.Month == 1;
        }

        public static string WindowLabel(SaveGame save)
        {
            DateTime date = Career.RoundDate(save, Math.Max(1, save.CurrentRound + 1));
            if (date.Month == 7 || date.Month == 8 || (date.Month == 9 && date.Day <= 1))
                return "夏季转会窗 · 8 月至 9 月 1 日";
            if (date.Month == 1) return "冬季转会窗 · 1 月";
            if (date.Month < 7) return "冬季窗已关闭 · 夏窗 7 月开启";
            return "夏季窗已关闭 · 冬窗 1 月开启";
        }

        public class OfferOutcome
        {
            public string Status;
            public double Price;
            public string Message;
        }

        public static NegotiationState Negotiation(World world, SaveGame save, Player player)
        {
            NegotiationState state;
            if (save.Negotiations.TryGetValue(player.Id, out state)) return state;
            bool blocked;
            double asking = AskingFor(world, save, player, out blocked);
            state = NewNegotiation(asking, "floor:" + player.Id, (world.Team(player.TeamId) != null && world.Team(player.TeamId).Strength >= 82));
            state.FromTeamId = player.TeamId;
            save.Negotiations[player.Id] = state;
            return state;
        }

        public static OfferOutcome MakeOffer(World world, SaveGame save, Player player, double offer,
            double wageOffer = 0, int contractYears = 3)
        {
            OfferOutcome outcome = new OfferOutcome();
            Team team = world.Team(save.TeamId);
            if (team == null) { outcome.Status = "error"; outcome.Message = "找不到你的球队"; return outcome; }
            if (player.TeamId == save.TeamId) { outcome.Status = "error"; outcome.Message = "他已经在你队里"; return outcome; }
            if (!TransferWindowOpen(save)) { outcome.Status = "error"; outcome.Message = "转会窗已关闭"; return outcome; }
            if (team.Players.Count >= MaxSquad) { outcome.Status = "error"; outcome.Message = "阵容已满（26 人）"; return outcome; }

            string interest = InterestOf(player, team.Strength);
            if (interest == "refuse") { outcome.Status = "error"; outcome.Message = player.Name + " 无意加盟"; return outcome; }
            bool blocked;
            double asking = AskingFor(world, save, player, out blocked);
            if (blocked) { outcome.Status = "error"; outcome.Message = player.Name + " 是对方的非卖品"; return outcome; }

            double wage = DemandedWage(player, interest);
            if (wageOffer > 0 && wageOffer < wage * 0.98)
            {
                outcome.Status = "error";
                outcome.Message = "球员拒绝个人条款，他要求至少 " + Money(wage) + " 年薪";
                return outcome;
            }
            if (wageOffer > 0) wage = wageOffer;
            if (WageBill(team, save) + wage > save.WageBudget)
            {
                outcome.Status = "error"; outcome.Message = "工资空间不足（需要 " + Money(wage) + " 年薪）"; return outcome;
            }
            if (save.Budget < TransferCost(offer, wage))
            {
                outcome.Status = "error"; outcome.Message = "转会预算不足（含经纪费和签字费）"; return outcome;
            }

            NegotiationState neg = Negotiation(world, save, player);
            if (!string.IsNullOrEmpty(neg.FromTeamId) && player.TeamId != neg.FromTeamId)
            {
                save.Negotiations.Remove(player.Id);
                outcome.Status = "error"; outcome.Message = "球员已经转会，原谈判作废"; return outcome;
            }
            if (neg.Dead) { outcome.Status = "error"; outcome.Message = "对方已经关闭谈判"; return outcome; }

            NegotiationState next;
            string kind = EvaluateOffer(neg, asking, offer, out next);
            save.Negotiations[player.Id] = next;
            if (kind == "accept")
            {
                double price = Math.Min(offer, asking);
                if (save.Budget < TransferCost(price, wage))
                {
                    outcome.Status = "error"; outcome.Message = "预算不足（含经纪费和签字费）"; return outcome;
                }
                CompleteSign(world, save, player, price, wage, contractYears);
                outcome.Status = "accept";
                outcome.Price = price;
                outcome.Message = "已签下 " + player.Name + "，" + Money(price) + "，年薪 " + Money(wage);
                return outcome;
            }
            if (kind == "counter")
            {
                outcome.Status = "counter";
                outcome.Price = next.Counter;
                outcome.Message = "对方还价 " + Money(next.Counter);
                return outcome;
            }
            outcome.Status = "dead";
            outcome.Message = next.Dead ? "对方已经关闭谈判" : "报价被拒绝";
            return outcome;
        }

        public static OfferOutcome AcceptCounter(World world, SaveGame save, Player player, double wageOffer = 0, int contractYears = 3)
        {
            OfferOutcome bad = new OfferOutcome();
            bad.Status = "error";
            NegotiationState state;
            if (player == null || !save.Negotiations.TryGetValue(player.Id, out state) || state.Counter <= 0)
            {
                bad.Message = "没有可接受的还价"; return bad;
            }
            if (state.Dead) { bad.Message = "对方已经关闭谈判"; return bad; }
            if (!string.IsNullOrEmpty(state.FromTeamId) && player.TeamId != state.FromTeamId)
            {
                save.Negotiations.Remove(player.Id);
                bad.Message = "球员已经转会，原谈判作废"; return bad;
            }
            Team team = world.Team(save.TeamId);
            if (team == null) { bad.Message = "找不到球队"; return bad; }
            string interest = InterestOf(player, team.Strength);
            double wage = DemandedWage(player, interest);
            if (wageOffer > 0 && wageOffer < wage * 0.98)
            {
                bad.Message = "球员拒绝个人条款，他要求至少 " + Money(wage) + " 年薪"; return bad;
            }
            if (wageOffer > 0) wage = wageOffer;
            string problem = DealProblem(world, save, player, state.Counter, wage);
            if (!string.IsNullOrEmpty(problem)) { bad.Message = problem; return bad; }
            CompleteSign(world, save, player, state.Counter, wage, contractYears);
            OfferOutcome ok = new OfferOutcome();
            ok.Status = "accept"; ok.Price = state.Counter;
            ok.Message = "已签下 " + player.Name + "，" + Money(state.Counter);
            return ok;
        }

        /// <summary>接受还价/确认交易前统一检查：转会窗、阵容、工资、预算、球员归属。</summary>
        private static string DealProblem(World world, SaveGame save, Player player, double fee, double wage)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return "找不到你的球队";
            if (player == null) return "找不到球员";
            if (player.TeamId == save.TeamId) return "他已经在你队里";
            if (!TransferWindowOpen(save)) return "转会窗已关闭";
            if (team.Players.Count >= MaxSquad) return "阵容已满（26 人）";
            if (InterestOf(player, team.Strength) == "refuse") return player.Name + " 无意加盟";
            if (WageBill(team, save) + wage > save.WageBudget) return "工资空间不足";
            if (save.Budget < TransferCost(fee, wage)) return "转会预算不足（含经纪费和签字费）";
            return "";
        }

        public static double ReleaseClause(SaveGame save, Player player)
        {
            double clause;
            if (save.ReleaseClauses.TryGetValue(player.Id, out clause)) return clause;
            return 0;
        }

        public static OfferOutcome PayReleaseClause(World world, SaveGame save, Player player)
        {
            OfferOutcome outcome = new OfferOutcome();
            Team team = world.Team(save.TeamId);
            if (team == null) return outcome;
            if (!TransferWindowOpen(save)) { outcome.Status = "error"; outcome.Message = "转会窗已关闭"; return outcome; }
            if (team.Players.Count >= MaxSquad) { outcome.Status = "error"; outcome.Message = "阵容已满（26 人）"; return outcome; }
            double clause = ReleaseClause(save, player);
            if (clause <= 0) { outcome.Status = "error"; outcome.Message = "这名球员没有解约金条款"; return outcome; }
            if (InterestOf(player, team.Strength) == "refuse") { outcome.Status = "error"; outcome.Message = player.Name + " 无意加盟"; return outcome; }
            double wage = DemandedWage(player, InterestOf(player, team.Strength));
            if (save.Budget < TransferCost(clause, wage)) { outcome.Status = "error"; outcome.Message = "解约金和附加费用不足"; return outcome; }
            if (WageBill(team, save) + wage > save.WageBudget) { outcome.Status = "error"; outcome.Message = "工资空间不足"; return outcome; }
            CompleteSign(world, save, player, clause, wage, 3);
            save.TransferLog[0].Kind = "release-clause";
            outcome.Status = "accept";
            outcome.Price = clause;
            outcome.Message = "支付解约金签下 " + player.Name + "：" + Money(clause);
            return outcome;
        }

        private static double AgentFee(double fee) { return Math.Round(fee * 0.04 * 10) / 10.0; }
        private static double SigningBonus(double wage) { return Math.Round(wage * 0.2 * 10) / 10.0; }
        private static double TransferCost(double fee, double wage) { return fee + AgentFee(fee) + SigningBonus(wage); }

        private static void CompleteSign(World world, SaveGame save, Player player, double fee, double wage, int contractYears)
        {
            Team seller = world.Team(player.TeamId);
            Team buyer = world.Team(save.TeamId);
            foreach (List<Player> additions in save.WorldAdditions.Values)
                additions.RemoveAll(p => p.Id == player.Id);
            if (seller != null) seller.Players.RemoveAll(p => p.Id == player.Id);
            if (buyer != null && !buyer.Players.Any(p => p.Id == player.Id))
            {
                player.TeamId = buyer.Id;
                buyer.Players.Add(player);
            }
            if (!save.TransfersIn.Any(p => p.Id == player.Id))
                save.TransfersIn.Add(player);
            if (!save.TransfersOut.Contains(player.Id))
                save.TransfersOut.Add(player.Id);
            double agent = AgentFee(fee);
            double bonus = SigningBonus(wage);
            save.Budget = (int)Math.Round(save.Budget - fee - agent - bonus);
            save.TransferSpend += (int)Math.Round(fee);
            save.AgentFees += (int)Math.Round(agent);
            save.SigningBonuses += (int)Math.Round(bonus);
            save.Contracts[player.Id] = save.Season + Math.Max(1, Math.Min(5, contractYears));
            save.Wages[player.Id] = Math.Round(wage * 10) / 10.0;
            save.Potential[player.Id] = Math.Max(player.Overall, PotentialFor(save, player));
            SetMorale(save, player, 68);
            save.Negotiations.Remove(player.Id);
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = true,
                PlayerName = player.Name, Club = seller != null ? seller.Short : "原俱乐部", Fee = fee
            });
            if (save.TransferLog.Count > 40) save.TransferLog.RemoveAt(save.TransferLog.Count - 1);
            AddMessage(save, "转会完成", "transfer", "签下 " + player.Name,
                "从 " + (seller != null ? seller.Name : "原俱乐部") + " 签下 " + player.Name + "，转会费 " + Money(fee) + "，年薪 " + Money(wage) + "。");
            world.Index();
        }

        public static string SellPlayer(World world, SaveGame save, Player player)
        {
            Team team = world.Team(save.TeamId);
            if (player == null || team == null || !team.Players.Any(p => p.Id == player.Id)) return "他不在你的阵容里";
            if (IsLoanedToUser(save, player)) return "租入球员不能出售";
            if (team.Players.Count <= MinSquad) return "阵容不能少于 16 人";
            if (!TransferWindowOpen(save)) return "转会窗已关闭";
            double price = SellingPrice(player);
            Team buyer = PickBuyer(world, save, player);
            team.Players.RemoveAll(p => p.Id == player.Id);
            if (!save.TransfersOut.Contains(player.Id)) save.TransfersOut.Add(player.Id);
            save.TransfersIn.RemoveAll(p => p.Id == player.Id);
            if (buyer != null)
            {
                List<Player> additions;
                if (!save.WorldAdditions.TryGetValue(buyer.Id, out additions))
                {
                    additions = new List<Player>();
                    save.WorldAdditions[buyer.Id] = additions;
                }
                if (!additions.Any(p => p.Id == player.Id))
                {
                    player.TeamId = buyer.Id;
                    additions.Add(player);
                }
            }
            double directAgent = AgentFee(price);
            save.Budget = (int)Math.Round(save.Budget + price - directAgent);
            save.TransferIncome += (int)Math.Round(price);
            save.AgentFees += (int)Math.Round(directAgent);
            save.Lineup.Remove(player.Id);
            save.Unhappy.Remove(player.Id);
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = false,
                PlayerName = player.Name, Club = buyer != null ? buyer.Short : "自由转会", Fee = price
            });
            if (save.TransferLog.Count > 40) save.TransferLog.RemoveAt(save.TransferLog.Count - 1);
            AddMessage(save, "转会完成", "transfer", "出售 " + player.Name,
                player.Name + " 已" + (buyer != null ? "加盟 " + buyer.Name : "自由离队") + "，收入 " + Money(price) + "。");
            world.Index();
            return "已出售 " + player.Name + "：" + Money(price);
        }

        private static Team PickBuyer(World world, SaveGame save, Player player)
        {
            Rng rng = new Rng(Hash("buyer:" + save.Season + ":" + save.CurrentRound + ":" + player.Id));
            double value = PlayerValue(player);
            List<Team> candidates = world.TeamsByLeague[save.LeagueId]
                .Where(t => t.Id != save.TeamId && t.Players.Count < MaxSquad)
                .Where(t => t.Strength >= player.Overall - 10)
                .Where(t => value <= 30 + t.Strength * 1.3)
                .OrderBy(t => Math.Abs(t.Strength - player.Overall)).Take(4).ToList();
            if (candidates.Count == 0) return null;
            return candidates[rng.Next(candidates.Count)];
        }

        public static string SignFreeAgent(World world, SaveGame save, Player player)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return "找不到球队";
            if (team.Players.Count >= MaxSquad) return "阵容已满（26 人）";
            double wage = PlayerWage(player);
            if (WageBill(team, save) + wage > save.WageBudget) return "工资空间不足";
            if (!save.FreeAgents.Any(p => p.Id == player.Id)) return "他已经不在自由市场";
            save.FreeAgents.RemoveAll(p => p.Id == player.Id);
            player.TeamId = team.Id;
            team.Players.Add(player);
            save.TransfersIn.Add(player);
            save.Contracts[player.Id] = save.Season + 3;
            save.Wages[player.Id] = wage;
            SetMorale(save, player, 60);
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = true,
                PlayerName = player.Name, Club = "自由身", Fee = 0
            });
            AddMessage(save, "转会完成", "transfer", "签下自由球员 " + player.Name,
                "以免签方式签下 " + player.Name + "，年薪 " + Money(wage) + "，合同 3 年。");
            world.Index();
            return "签下 " + player.Name + "，年薪 " + Money(wage);
        }

        /* ------------------------------------------------------------------ */
        /* 合同                                                                */
        /* ------------------------------------------------------------------ */

        /// <summary>在转会预算和工资帽之间调拨（正数=转会→工资，负数=工资→转会）。</summary>
        public static string ShiftBudget(World world, SaveGame save, int amountToWage)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return "找不到球队";
            if (amountToWage > 0)
            {
                if (save.Budget < amountToWage) return "转会预算不足";
                save.Budget -= amountToWage;
                save.WageBudget += amountToWage;
                AddMessage(save, "董事会", "board", "预算分配调整",
                    "从转会预算划出 " + Money(amountToWage) + " 到工资帽。");
                return "已把 " + Money(amountToWage) + " 从转会预算划到工资帽";
            }
            if (amountToWage < 0)
            {
                int amount = -amountToWage;
                if (save.WageBudget - amount < WageBill(team, save) + 1)
                    return "工资帽不能低于当前工资支出";
                save.WageBudget -= amount;
                save.Budget += amount;
                AddMessage(save, "董事会", "board", "预算分配调整",
                    "从工资帽划出 " + Money(amount) + " 到转会预算。");
                return "已把 " + Money(amount) + " 从工资帽划到转会预算";
            }
            return "没有调整";
        }

        public static string RenewContract(World world, SaveGame save, Player player, double wageOffer = 0, int years = 3)
        {
            Team team = world.Team(save.TeamId);
            if (player == null || team == null || !team.Players.Any(p => p.Id == player.Id)) return "他不在你的阵容里";
            if (IsLoanedToUser(save, player)) return "租入球员不能续约";
            int span = Math.Max(1, Math.Min(5, years));
            double fee = Math.Round(PlayerValue(player) * 0.15 * 10) / 10.0;
            if (save.Budget < fee) return "预算不足，签字费需要 " + Money(fee);
            double currentWage = PlayerWage(save, player);
            if (wageOffer <= 0) wageOffer = currentWage;
            if (wageOffer < currentWage * 0.98)
                return "球员要求至少 " + Money(currentWage) + " 年薪";
            if (WageBill(team, save) - currentWage + wageOffer > save.WageBudget)
                return "工资空间不足";
            int morale = MoraleFor(save, player);
            double chance = 0.45 + (team.Strength - player.Overall) * 0.04 + morale / 300.0
                + (wageOffer / Math.Max(0.6, currentWage) - 1) * 0.35;
            chance = Math.Max(0.25, Math.Min(0.95, chance));
            Rng rng = new Rng(Hash("renew:" + player.Id + ":" + save.Season + ":" + wageOffer + ":" + span));
            if (rng.NextDouble() > chance)
            {
                SetMorale(save, player, morale - 4);
                return player.Name + " 拒绝了续约";
            }
            save.Budget = (int)Math.Round(save.Budget - fee);
            int newEnd = Math.Max(ContractEnd(save, player), save.Season + span);
            save.Contracts[player.Id] = newEnd;
            save.Wages[player.Id] = Math.Round(wageOffer * 10) / 10.0;
            SetMorale(save, player, morale + 5);
            AddMessage(save, "合同", "contract", player.Name + " 续约 " + span + " 年",
                "签字费 " + Money(fee) + "，年薪 " + Money(wageOffer) + "，新合同到 " + newEnd + " 赛季结束。");
            return player.Name + " 续约 " + span + " 年，签字费 " + Money(fee);
        }

        /* ------------------------------------------------------------------ */
        /* 青训                                                                */
        /* ------------------------------------------------------------------ */

        public static List<Player> GenerateYouth(SaveGame save, Team team, int count)
        {
            List<Player> list = new List<Player>();
            for (int i = 0; i < count; i++)
            {
                Rng rng = new Rng(Hash("youth:" + team.Id + ":" + save.Season + ":" + i + ":" + save.YouthLevel + ":" + save.Youth.Count));
                string[] positions = { "GK", "CB", "LB", "RB", "DM", "CM", "AM", "LW", "RW", "ST" };
                string position = positions[rng.Next(positions.Length)];
                int overall = 44 + rng.Next(8) + save.YouthLevel * 2;
                Player player = new Player();
                player.Id = "youth:" + team.Id + ":" + save.Season + ":" + i + ":" + rng.Next(1000);
                player.Name = NameGenerator.YouthName(team.LeagueId, rng);
                player.Position = position;
                player.Age = 16 + rng.Next(4);
                player.Overall = overall;
                player.TeamId = "";
                player.Attributes = YouthAttributes(position, overall, rng);
                int potential = Math.Min(94, overall + 14 + rng.Next(16) + save.YouthLevel);
                save.Potential[player.Id] = potential;
                save.PlayerMorale[player.Id] = 62;
                list.Add(player);
            }
            return list;
        }

        private static Attributes YouthAttributes(string position, int overall, Rng rng)
        {
            Attributes a = new Attributes();
            a.Pace = overall + rng.Next(9) - 4;
            a.Strength = overall + rng.Next(9) - 4;
            a.Stamina = overall + rng.Next(9) - 4;
            a.Technique = overall + rng.Next(9) - 4;
            a.Passing = overall + rng.Next(9) - 4;
            a.Finishing = overall + rng.Next(9) - 4;
            a.Defending = overall + rng.Next(9) - 4;
            a.Positioning = overall + rng.Next(9) - 4;
            a.Vision = overall + rng.Next(9) - 4;
            a.Decisions = overall + rng.Next(9) - 4;
            string group = Positions.Group(position);
            if (position == "GK") { a.Positioning += 8; a.Decisions += 6; a.Finishing -= 15; a.Pace -= 6; }
            else if (group == "DEF") { a.Defending += 8; a.Strength += 5; a.Finishing -= 9; }
            else if (group == "MID") { a.Passing += 7; a.Vision += 6; a.Defending += 2; }
            else { a.Finishing += 9; a.Pace += 6; a.Defending -= 8; }
            a.Pace = ClampAttr(a.Pace); a.Strength = ClampAttr(a.Strength); a.Stamina = ClampAttr(a.Stamina);
            a.Technique = ClampAttr(a.Technique); a.Passing = ClampAttr(a.Passing); a.Finishing = ClampAttr(a.Finishing);
            a.Defending = ClampAttr(a.Defending); a.Positioning = ClampAttr(a.Positioning); a.Vision = ClampAttr(a.Vision);
            a.Decisions = ClampAttr(a.Decisions);
            return a;
        }

        private static int ClampAttr(int value) { return Math.Max(30, Math.Min(95, value)); }



        public static string PromoteYouth(World world, SaveGame save, Player player)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return "找不到球队";
            if (team.Players.Count >= MaxSquad) return "阵容已满（26 人）";
            double wage = PlayerWage(player);
            if (WageBill(team, save) + wage > save.WageBudget) return "工资空间不足";
            if (!save.Youth.Any(p => p.Id == player.Id)) return "他不在青训营";
            save.Youth.RemoveAll(p => p.Id == player.Id);
            player.TeamId = team.Id;
            team.Players.Add(player);
            save.TransfersIn.Add(player);
            save.Contracts[player.Id] = save.Season + 3;
            save.Wages[player.Id] = PlayerWage(player);
            SetMorale(save, player, 66);
            save.TransferLog.Insert(0, new TransferRecord
            {
                Season = save.Season, Round = save.CurrentRound, Incoming = true,
                PlayerName = player.Name, Club = "青训营", Fee = 0
            });
            AddMessage(save, "青训", "youth", "青训球员 " + player.Name + " 升入一线队",
                "他今年 " + player.Age + " 岁，当前能力 " + player.Overall + "，潜力 " + PotentialFor(save, player) + "。");
            world.Index();
            return player.Name + " 已升入一线队";
        }

        public static string UpgradeYouth(SaveGame save)
        {
            if (save.YouthLevel >= 5) return "青训营已经满级";
            int cost = 12 + save.YouthLevel * 8;
            if (save.Budget < cost) return "预算不足，升级需要 " + Money(cost);
            save.Budget -= cost;
            save.YouthLevel++;
            AddMessage(save, "青训", "youth", "青训营升级到 Lv." + save.YouthLevel,
                "投入 " + Money(cost) + " 改善设施。以后出现的年轻人初始能力和潜力都会更高。");
            return "青训营升级到 Lv." + save.YouthLevel + "，花费 " + Money(cost);
        }

        /* ------------------------------------------------------------------ */
        /* 球探网络                                                            */
        /* ------------------------------------------------------------------ */

        public static readonly string[] ScoutRegionKeys = { "england", "spain", "brazil", "argentina", "africa", "asia" };

        public static void EnsureScoutCandidates(SaveGame save)
        {
            while (save.ScoutCandidates.Count < 3)
                save.ScoutCandidates.Add(GenerateScoutCandidate(save, save.ScoutCandidates.Count));
        }

        private static Scout GenerateScoutCandidate(SaveGame save, int index)
        {
            Rng rng = new Rng(Hash("scout:" + save.Season + ":" + index + ":" + save.ScoutCandidates.Count));
            string region = ScoutRegionKeys[rng.Next(ScoutRegionKeys.Length)];
            int level = 1 + rng.Next(3);
            Scout scout = new Scout();
            scout.Id = "scout-candidate:" + save.Season + ":" + index + ":" + rng.Next(1000);
            scout.Name = NameGenerator.ScoutName(rng);
            scout.Region = region;
            scout.Level = level;
            scout.Wage = Math.Round((0.1 + level * 0.1) * 10) / 10.0;
            scout.AssignmentRounds = 0;
            string[] specialties = { "青年才俊", "南美市场", "身体天赋", "技术型中场", "门前嗅觉" };
            scout.Specialty = specialties[rng.Next(specialties.Length)];
            return scout;
        }

        public static string HireScout(SaveGame save, string scoutId)
        {
            Scout scout = save.ScoutCandidates.FirstOrDefault(s => s.Id == scoutId);
            if (scout == null) return "这名球探已经不在市场上";
            int cost = 2 + scout.Level * 2;
            if (save.Budget < cost) return "预算不足，雇佣需要 " + Money(cost);
            save.Budget -= cost;
            save.ScoutCandidates.Remove(scout);
            while (save.ScoutCandidates.Count < 3)
                save.ScoutCandidates.Add(GenerateScoutCandidate(save, save.ScoutCandidates.Count + 11));
            scout.AssignmentRounds = 0;
            save.Scouts.Add(scout);
            AddMessage(save, "球探网络", "scout", "雇佣球探 " + scout.Name,
                scout.Name + " 加入球探组，擅长" + scout.Specialty + "，可以派往 " + NameGenerator.RegionLabel(scout.Region) + " 等地。");
            return "已雇佣球探 " + scout.Name + "，花费 " + Money(cost);
        }

        public static string AssignScout(SaveGame save, string scoutId, string region)
        {
            Scout scout = save.Scouts.FirstOrDefault(s => s.Id == scoutId);
            if (scout == null) return "找不到这名球探";
            if (scout.AssignmentRounds > 0) return "他还在外地考察";
            int cost = Math.Max(1, (int)Math.Round(scout.Wage * 5));
            if (save.Budget < cost) return "派遣经费不足，需要 " + Money(cost);
            save.Budget -= cost;
            scout.Region = region;
            scout.AssignmentRounds = 3;
            AddMessage(save, "球探网络", "scout", scout.Name + " 前往" + NameGenerator.RegionLabel(region),
                "球探将在 3 轮后带回一份年轻球员报告。派遣经费 " + Money(cost) + "。");
            return scout.Name + " 已前往" + NameGenerator.RegionLabel(region) + "，3 轮后回报";
        }

        /// <summary>每轮推进一次球探任务；完成时带回来一名地区小将。</summary>
        public static void AdvanceScouts(SaveGame save)
        {
            bool changed = false;
            foreach (Scout scout in save.Scouts)
            {
                if (scout.AssignmentRounds <= 0) continue;
                scout.AssignmentRounds--;
                changed = true;
                if (scout.AssignmentRounds > 0) continue;
                Player prospect = GenerateScoutProspect(save, scout);
                save.ScoutProspects.Insert(0, prospect);
                if (save.ScoutProspects.Count > 12) save.ScoutProspects.RemoveAt(save.ScoutProspects.Count - 1);
                AddMessage(save, "球探报告", "scout", scout.Name + " 发现 " + prospect.Name,
                    "在" + NameGenerator.RegionLabel(scout.Region) + "发现 " + prospect.Age + " 岁的 " + Positions.Label(prospect.Position) +
                    "，当前能力 " + prospect.Overall + "，潜力 " + PotentialFor(save, prospect) + "。可以签入青训营。");
            }
            if (changed && save.ScoutProspects.Count > 12) save.ScoutProspects.RemoveRange(12, save.ScoutProspects.Count - 12);
        }

        public static Player GenerateScoutProspect(SaveGame save, Scout scout)
        {
            Rng rng = new Rng(Hash("prospect:" + scout.Id + ":" + save.Season + ":" + save.CurrentRound + ":" + save.ScoutProspects.Count));
            string[] positions = { "GK", "CB", "LB", "RB", "DM", "CM", "AM", "LW", "RW", "ST" };
            string position = positions[rng.Next(positions.Length)];
            int overall = 46 + scout.Level * 3 + rng.Next(8) + save.YouthLevel * 2;
            Player player = new Player();
            player.Id = "scout-prospect:" + save.Season + ":" + save.CurrentRound + ":" + save.ScoutProspects.Count + ":" + rng.Next(1000);
            player.Name = NameGenerator.ProspectName(scout.Region, rng);
            player.Position = position;
            player.Age = 16 + rng.Next(4);
            player.Overall = overall;
            player.TeamId = "scout";
            player.Attributes = YouthAttributes(position, overall, rng);
            save.Potential[player.Id] = Math.Min(94, overall + 16 + rng.Next(12) + scout.Level * 2);
            save.PlayerMorale[player.Id] = 65;
            return player;
        }

        public static string SignProspect(SaveGame save, string playerId)
        {
            Player player = save.ScoutProspects.FirstOrDefault(p => p.Id == playerId);
            if (player == null) return "这份球探报告已经过期";
            int cost = 2;
            if (save.Budget < cost) return "签入需要 " + Money(cost);
            if (save.Youth.Count >= 9) return "青训营已经满员（9 人）";
            save.Budget -= cost;
            save.ScoutProspects.RemoveAll(p => p.Id == playerId);
            save.Youth.Add(player);
            AddMessage(save, "青训", "youth", "签下球探苗子 " + player.Name,
                player.Name + " 已进入青训营，潜力 " + PotentialFor(save, player) + "，等待提拔。");
            return "已把 " + player.Name + " 签入青训营，花费 " + Money(cost);
        }

        /* ------------------------------------------------------------------ */
        /* 赛前/赛后新闻                                                       */
        /* ------------------------------------------------------------------ */

        private static readonly string[][] Rivalries = new string[][]
        {
            new string[] { "real-madrid", "barcelona", "国家德比" },
            new string[] { "real-madrid", "atletico", "马德里德比" },
            new string[] { "barcelona", "espanyol", "巴塞罗那德比" },
            new string[] { "sevilla", "betis", "塞维利亚德比" },
            new string[] { "inter", "milan", "米兰德比" },
            new string[] { "juventus", "inter", "意大利国家德比" },
            new string[] { "roma", "lazio", "罗马德比" },
            new string[] { "bayern", "dortmund", "德国国家德比" },
            new string[] { "psg", "marseille", "法国国家德比" },
            new string[] { "arsenal", "tottenham", "北伦敦德比" },
            new string[] { "liverpool", "man-united", "英格兰国家德比" },
            new string[] { "man-city", "man-united", "曼彻斯特德比" }
        };

        private static string Rivalry(string a, string b)
        {
            foreach (string[] item in Rivalries)
                if ((item[0] == a && item[1] == b) || (item[0] == b && item[1] == a)) return item[2];
            return "";
        }

        public static string RivalClubId(string teamId)
        {
            if (teamId == "real-madrid") return "barcelona";
            if (teamId == "barcelona") return "real-madrid";
            if (teamId == "atletico") return "real-madrid";
            if (teamId == "espanyol") return "barcelona";
            if (teamId == "sevilla") return "betis";
            if (teamId == "betis") return "sevilla";
            if (teamId == "inter") return "milan";
            if (teamId == "milan") return "inter";
            if (teamId == "juventus") return "inter";
            if (teamId == "roma") return "lazio";
            if (teamId == "lazio") return "roma";
            if (teamId == "bayern") return "dortmund";
            if (teamId == "dortmund") return "bayern";
            if (teamId == "psg") return "marseille";
            if (teamId == "marseille") return "psg";
            if (teamId == "arsenal") return "tottenham";
            if (teamId == "tottenham") return "arsenal";
            if (teamId == "liverpool") return "man-united";
            if (teamId == "man-united") return "liverpool";
            if (teamId == "man-city") return "man-united";
            return "";
        }

        public static void MaybeTransferInquiry(World world, SaveGame save)
        {
            if (save.CurrentRound != 16 && save.CurrentRound != 20) return;
            Team team = world.Team(save.TeamId);
            if (team == null || team.Players.Count == 0) return;
            Rng rng = new Rng(Hash("inquiry:" + save.Season + ":" + save.CurrentRound));
            Player target = team.Players[rng.Next(team.Players.Count)];
            Team admirer = world.Teams.Where(t => t.Id != team.Id && t.Strength >= target.Overall - 4)
                .OrderByDescending(t => t.Strength).FirstOrDefault();
            if (admirer == null) return;
            AddMessage(save, "转会市场", "transfer", admirer.Name + " 询问 " + target.Name,
                "对方希望了解球员的合同情况和今夏/冬窗的转会意向。你可以继续观察，或在转会页决定是否出售。");
        }

        public static string SendScout(World world, SaveGame save)
        {
            Fixture next = Career.NextUserFixture(save);
            if (next == null) return "本赛季已经没有下一场比赛";
            if (save.ScoutMissionRound == next.Round) return "分析组已经派出，等待报告";
            if (save.Budget < 2) return "分析组费用需要 " + Money(2);
            Rng rng = new Rng(Hash("scout-report:" + next.Round + ":" + save.TeamId));
            string[] advice = { "高位逼抢", "强打左路", "强打右路", "多打直塞", "收缩防反", "多打远射" };
            save.ScoutMissionRound = next.Round;
            save.ScoutOpponent = next.HomeId == save.TeamId ? next.AwayId : next.HomeId;
            save.ScoutAdvice = advice[rng.Next(advice.Length)];
            double accuracy = LeagueLife.ScoutAccuracy(save);
            save.ScoutCorrect = rng.NextDouble() < accuracy;
            save.ScoutAdopted = false;
            save.Budget -= 2;
            AddMessage(save, "分析组", "analyst", "赛前报告已送达",
                "分析组已经考察 " + world.Team(save.ScoutOpponent).Name + "，建议：" + save.ScoutAdvice +
                "。情报准确度约 " + (int)Math.Round(LeagueLife.ScoutAccuracy(save) * 100) +
                "%（教练组信任 " + save.CoachTrust + "）：" + LeagueLife.CoachTrustLabel(save) + "。");
            return "分析组已出发，赛前会给出报告（费用 2M）";
        }

        public static string MediaOutlet(SaveGame save)
        {
            if (save.LeagueId == "pl") return "泰晤士报";
            if (save.LeagueId == "laliga") return "马卡报";
            if (save.LeagueId == "seriea") return "米兰体育报";
            if (save.LeagueId == "bundesliga") return "图片报";
            if (save.LeagueId == "ligue-1") return "队报";
            return "天空体育";
        }

        public static string PreMatchHeadline(World world, SaveGame save, Fixture fixture)
        {
            Team user = world.Team(save.TeamId);
            bool home = fixture.HomeId == save.TeamId;
            Team opponent = world.Team(home ? fixture.AwayId : fixture.HomeId);
            if (user == null || opponent == null) return "";
            string outlet = MediaOutlet(save);
            string rivalry = Rivalry(user.Id, opponent.Id);
            int position = Career.UserPosition(world, save);
            string form = save.FormResults == null || save.FormResults.Count == 0 ? "赛季刚刚开始" :
                save.FormResults.Take(3).Count(r => OutcomeOf(r) == "W") + " 胜 / " +
                save.FormResults.Take(3).Count(r => OutcomeOf(r) == "D") + " 平 / " +
                save.FormResults.Take(3).Count(r => OutcomeOf(r) == "L") + " 负";
            if (rivalry.Length > 0)
                return outlet + "：" + rivalry + "前夜，" + (home ? "主场" : "客场") +
                    "气氛已经被点燃。球队各赛事近 3 场 " + form + "，这场比赛的结果会被放大解读。";
            if (position <= 4)
                return outlet + "：球队目前排名第 " + position + "，各赛事近 3 场 " + form + "。更衣室相信他们正在进入争冠节奏，但主帅拒绝提前谈论冠军。";
            if (position >= 16)
                return outlet + "：保级压力正在累积，球队各赛事近 3 场 " + form + "。今天的比赛被视为一场六分战，董事会也在关注看台情绪。";
            if (save.FanSupport < 40)
                return outlet + "：看台上的耐心正在消耗。球迷组织要求球队在主场给出回应，而不是继续解释过程。";
            return outlet + "：赛前发布会上，主教练强调球队只专注于这 90 分钟。对手 " + opponent.Short +
                " 的排名和近期状态都被反复提及。";
        }

        public static string PostMatchHeadline(World world, SaveGame save, Fixture fixture, MatchResultData result)
        {
            Team user = world.Team(save.TeamId);
            bool home = fixture.HomeId == save.TeamId;
            Team opponent = world.Team(home ? fixture.AwayId : fixture.HomeId);
            if (user == null || opponent == null) return "";
            int gf = home ? result.HomeGoals : result.AwayGoals;
            int ga = home ? result.AwayGoals : result.HomeGoals;
            string outlet = MediaOutlet(save);
            string rivalry = Rivalry(user.Id, opponent.Id);
            string score = home ? result.HomeGoals + "-" + result.AwayGoals : result.AwayGoals + "-" + result.HomeGoals;
            if (gf > ga)
                return outlet + "：" + score + "，" + user.Short + " 拿下三分。" +
                    (rivalry.Length > 0 ? rivalry + "的胜利会被球迷记住很久。" : "球队终于把场面优势换成了结果。") +
                    (save.FanSupport < 45 ? "不过看台上的质疑声并没有完全消失。" : "更衣室的压力暂时得到了释放。");
            if (gf < ga)
                return outlet + "：" + score + "，" + user.Short + " 在 " + opponent.Short + " 面前失手。" +
                    (rivalry.Length > 0 ? "输掉" + rivalry + "的代价尤其沉重。" : "董事会和球迷都会要求解释。") +
                    " 接下来的赛程已经不允许继续犯错。";
            return outlet + "：" + score + "，双方各取一分。" +
                (rivalry.Length > 0 ? rivalry + "没有赢家。" : "球队在关键区域仍然缺少决定性。") +
                " 这场平局留下的争议，可能比比分本身更久。";
        }

        /* ------------------------------------------------------------------ */
        /* AI 俱乐部之间的转会                                                 */
        /* ------------------------------------------------------------------ */

        private static double AiWageBill(Team team)
        {
            return team.Players.Sum(p => PlayerWage(p));
        }

        private static string NeedPosition(Team team)
        {
            string[] groups = { "GK", "CB", "LB", "RB", "DM", "CM", "AM", "LW", "RW", "ST" };
            return groups.OrderBy(g => team.Players.Count(p => p.Position == g)).First();
        }

        public static void SimulateAiTransfers(World world, SaveGame save)
        {
            if (!TransferWindowOpen(save)) return;
            Rng rng = new Rng(Hash("ai-market:" + save.Season + ":" + save.CurrentRound));
            bool firstWindow = save.CurrentRound <= 2 && !save.AiTransfers.Any(t => t.Season == save.Season);
            if (!firstWindow && rng.NextDouble() > 0.42) return;
            List<Team> sellers = world.Teams.Where(t => t.Id != save.TeamId && t.Players.Count > 18).ToList();
            List<Team> buyers = world.Teams.Where(t => t.Id != save.TeamId && t.Players.Count < MaxSquad - 1).ToList();
            if (sellers.Count == 0 || buyers.Count == 0) return;
            int moves = 1 + rng.Next(2);
            for (int i = 0; i < moves; i++)
            {
                Team seller = sellers[rng.Next(sellers.Count)];
                Team buyer = buyers[rng.Next(buyers.Count)];
                if (seller.Id == buyer.Id || buyer.Players.Count >= MaxSquad) continue;
                int budget;
                if (!save.AiBudgets.TryGetValue(buyer.Id, out budget)) budget = FinanceBudget(buyer);
                int wageCap;
                if (!save.AiWageBudgets.TryGetValue(buyer.Id, out wageCap)) wageCap = WageAllowance(buyer.Strength) * 3;
                string need = NeedPosition(buyer);
                List<Player> candidates = seller.Players
                    .Where(p => p.Age <= 30 && PlayerValue(p) <= budget && PlayerValue(p) <= buyer.Strength * 1.15)
                    .OrderByDescending(p => p.Position == need ? 2 : 0)
                    .ThenByDescending(p => save.Unhappy.Contains(p.Id) ? 1 : 0)
                    .ThenByDescending(p => PlayerValue(p)).Take(6).ToList();
                if (candidates.Count == 0) continue;
                Player player = candidates[rng.Next(candidates.Count)];
                double wage = PlayerWage(player);
                if (AiWageBill(buyer) + wage > wageCap) continue;
                double fee = Math.Round(PlayerValue(player) * (0.9 + rng.NextDouble() * 0.25) * 10) / 10.0;
                if (fee > budget) continue;
                seller.Players.RemoveAll(p => p.Id == player.Id);
                player.TeamId = buyer.Id;
                buyer.Players.Add(player);
                save.AiBudgets[buyer.Id] = Math.Max(0, budget - (int)Math.Round(fee));
                int sellerBudget;
                save.AiBudgets.TryGetValue(seller.Id, out sellerBudget);
                save.AiBudgets[seller.Id] = sellerBudget + (int)Math.Round(fee);
                save.Contracts[player.Id] = save.Season + 3;
                save.Unhappy.Remove(player.Id);
                save.TransferRequests.Remove(player.Id);
                save.MissedRounds[player.Id] = 0;
                save.PlayerLastPlayed[player.Id] = save.CurrentRound;
                if (save.Actors != null) save.Actors.Remove(player.Id);
                save.AiTransfers.Add(new AiTransfer
                {
                    PlayerId = player.Id, FromId = seller.Id, ToId = buyer.Id,
                    Fee = fee, Season = save.Season, Round = save.CurrentRound
                });
                save.TransferLog.Insert(0, new TransferRecord
                {
                    Season = save.Season, Round = save.CurrentRound,
                    PlayerName = player.Name, Club = buyer.Short, Fee = fee, Kind = "ai"
                });
                save.News.Insert(0, "转会：" + player.Name + " 从 " + seller.Short + " 加盟 " + buyer.Short + "，费用 " + Money(fee) + "。");
            }
            while (save.AiTransfers.Count > 240) save.AiTransfers.RemoveAt(0);
            while (save.TransferLog.Count > 60) save.TransferLog.RemoveAt(save.TransferLog.Count - 1);
        }

        /* ------------------------------------------------------------------ */
        /* 赞助商                                                              */
        /* ------------------------------------------------------------------ */

        public static void MaybeSponsorOffer(World world, SaveGame save)
        {
            if (save.Sponsor != null || save.SponsorOffers.Count > 0) return;
            if (CurrentStreak(save, "W") < 3) return;
            Rng rng = new Rng(Hash("sponsor:" + save.Season + ":" + save.CurrentRound + ":" + save.TeamId));
            string[] names = { "城市银行", "远航航空", "疾风运动", "北辰能源", "海港集团" };
            int baseFixed = 8 + rng.Next(8);
            SponsorOffer safe = new SponsorOffer();
            safe.Id = "sponsor-safe:" + save.Season + ":" + save.CurrentRound;
            safe.Name = names[rng.Next(names.Length)];
            safe.Fixed = baseFixed;
            safe.Condition = "无附加条件";
            safe.TargetRank = 0;
            safe.Bonus = 0;
            safe.Penalty = 0;
            safe.Description = "固定赞助费立刻到账，适合稳健经营。";
            SponsorOffer bonus = new SponsorOffer();
            bonus.Id = "sponsor-bonus:" + save.Season + ":" + save.CurrentRound;
            bonus.Name = names[rng.Next(names.Length)];
            bonus.Fixed = Math.Max(4, baseFixed - 4);
            bonus.Condition = "赛季结束进入前 " + Math.Max(4, save.ObjectiveRank) + " 名";
            bonus.TargetRank = Math.Max(4, save.ObjectiveRank);
            bonus.Bonus = 12 + rng.Next(12);
            bonus.Penalty = 0;
            bonus.Description = "固定费用较低，但达成排名会获得额外奖金。";
            save.SponsorOffers.Add(bonus);
            save.SponsorOffers.Add(safe);
            AddMessage(save, "商务总监", "sponsor", "有赞助商注意到了球队",
                "三连胜带来了曝光度。两家赞助商发来报价，你可以在办公室的赞助商页面选择一份。");
        }

        public static string AcceptSponsor(SaveGame save, string offerId)
        {
            SponsorOffer offer = save.SponsorOffers.FirstOrDefault(o => o.Id == offerId);
            if (offer == null) return "这份报价已经失效";
            save.Sponsor = offer;
            save.SponsorOffers.Clear();
            save.SponsorIncome += offer.Fixed;
            save.Budget += offer.Fixed;
            AddMessage(save, offer.Name, "sponsor", "签约 " + offer.Name,
                "固定赞助费 " + Money(offer.Fixed) + " 已到账。" + offer.Condition + "。");
            return "已签下 " + offer.Name + "，固定赞助费 " + Money(offer.Fixed);
        }

        public static void SettleSponsor(World world, SaveGame save)
        {
            if (save.Sponsor == null) return;
            SponsorOffer sponsor = save.Sponsor;
            if (sponsor.TargetRank > 0)
            {
                int position = Career.UserPosition(world, save);
                if (position <= sponsor.TargetRank)
                {
                    save.Budget += sponsor.Bonus;
                    save.SponsorIncome += sponsor.Bonus;
                    AddMessage(save, sponsor.Name, "sponsor", "赞助奖金到账",
                        "球队最终排名第 " + position + "，达到合同条件，赞助商追加 " + Money(sponsor.Bonus) + "。");
                }
                else
                {
                    int penalty = Math.Min(sponsor.Bonus, save.Budget);
                    save.Budget -= penalty;
                    AddMessage(save, sponsor.Name, "sponsor", "赞助合同未达标",
                        "球队最终排名第 " + position + "，未达到前 " + sponsor.TargetRank + "，赞助商扣回 " + Money(penalty) + "。");
                }
            }
            save.Sponsor = null;
            save.SponsorOffers.Clear();
        }

        /* ------------------------------------------------------------------ */
        /* 球迷                                                                */
        /* ------------------------------------------------------------------ */

        public static int StadiumCapacity(Team team)
        {
            return 12000 + team.Strength * 500;
        }

        public static int GateIncome(Team team, Team opponent, int fanSupport)
        {
            double attraction = 0.55 + fanSupport / 300.0 + (opponent.Strength - 65) / 200.0;
            double attendance = Math.Max(0.35, Math.Min(1, attraction));
            return (int)Math.Round(StadiumCapacity(team) * attendance * 38 / 1000000.0);
        }

        public static string FanMood(int support)
        {
            if (support >= 85) return "狂热";
            if (support >= 70) return "满意";
            if (support >= 55) return "平静";
            if (support >= 40) return "不满";
            return "愤怒";
        }

        public static string HoldFanDay(World world, SaveGame save)
        {
            if (save.FanDayRound >= 0 && save.CurrentRound - save.FanDayRound < 5)
                return "距离上次球迷开放日太近了";
            int cost = 2;
            if (save.Budget < cost) return "预算不足，开放日需要 " + Money(cost);
            save.Budget -= cost;
            save.FanSupport = Math.Min(100, save.FanSupport + 5);
            save.Morale = Math.Min(100, save.Morale + 3);
            save.FanDayRound = save.CurrentRound;
            AddMessage(save, "球迷会", "fan", "球迷开放日",
                "俱乐部邀请球迷参观训练基地，球迷支持度 +5，更衣室士气 +3。");
            return "球迷开放日：支持度 +5，士气 +3";
        }

        /// <summary>
        /// 一场玩家正式比赛结束后的统一入口：写入跨赛事战绩、球迷/士气/董事会结算、
        /// 连胜连败触发事件，最后检查董事会是否解雇主帅。
        /// </summary>
        public static void ProcessUserMatch(World world, SaveGame save, Fixture fixture, MatchResultData result,
            string competition, string stage, string outcome)
        {
            if (save == null || fixture == null) return;
            AdvanceDate(save, fixture.Date);
            AddFormResult(save, fixture, competition, stage, outcome);
            bool league = competition == "联赛";
            ApplyMatchAftermath(world, save, fixture, result, outcome, league);
            ApplyStreakEvents(world, save, fixture, competition, stage, outcome);
            CheckBoardDismissal(world, save, outcome == "W" ? "战绩未达预期" : "连续失利导致董事会失去信任",
                fixture.Date);
            Career.RefreshPhase(save);
        }

        public static void AddFormResult(SaveGame save, Fixture fixture, string competition, string stage, string outcome)
        {
            if (save == null || fixture == null) return;
            if (save.FormResults == null) save.FormResults = new List<ResultRecord>();
            bool home = fixture.HomeId == save.TeamId;
            ResultRecord record = new ResultRecord();
            record.Round = fixture.Round;
            record.OpponentId = home ? fixture.AwayId : fixture.HomeId;
            record.Home = home;
            record.GoalsFor = home ? fixture.HomeGoals : fixture.AwayGoals;
            record.GoalsAgainst = home ? fixture.AwayGoals : fixture.HomeGoals;
            record.Date = fixture.Date;
            record.Competition = competition;
            record.Stage = stage;
            record.Outcome = outcome;
            save.FormResults.Insert(0, record);
            while (save.FormResults.Count > 20) save.FormResults.RemoveAt(save.FormResults.Count - 1);
        }

        /// <summary>所有正式比赛共用：杯赛/欧冠也影响球迷、团队士气、董事会信心和声望；门票只算联赛主场。</summary>
        public static void ApplyMatchAftermath(World world, SaveGame save, Fixture fixture, MatchResultData result,
            string outcome, bool league)
        {
            if (save == null || fixture == null) return;
            bool home = fixture.HomeId == save.TeamId;
            int gf = home ? result.HomeGoals : result.AwayGoals;
            int ga = home ? result.AwayGoals : result.HomeGoals;
            if (string.IsNullOrEmpty(outcome)) outcome = gf > ga ? "W" : gf == ga ? "D" : "L";
            bool win = outcome == "W";
            bool draw = outcome == "D";
            int fanDelta = win ? 2 : draw ? 0 : -2;
            if (win && gf >= 3) fanDelta += 1;
            if (!win && !draw && ga >= 3) fanDelta -= 1;
            save.FanSupport = Math.Max(0, Math.Min(100, save.FanSupport + fanDelta));
            int moraleDelta = win ? 5 : draw ? 1 : -5;
            save.Morale = Math.Max(0, Math.Min(100, save.Morale + moraleDelta));
            if (win)
            {
                save.Confidence = Math.Min(100, save.Confidence + 2);
                save.Reputation = Math.Min(100, save.Reputation + 1);
            }
            else if (!draw)
            {
                save.Confidence = Math.Max(0, save.Confidence - 3);
            }

            if (league && home)
            {
                Team team = world.Team(save.TeamId);
                Team opponent = world.Team(fixture.AwayId);
                if (team != null && opponent != null)
                {
                    int gate = GateIncome(team, opponent, save.FanSupport);
                    save.Budget += gate;
                    save.GateRevenue += gate;
                }
            }

            if (league && !string.IsNullOrEmpty(save.PromisedPlayerId) && save.PromiseRound == fixture.Round)
            {
                List<string> lineup = home ? result.HomeStarted : result.AwayStarted;
                Player promised = world.Player(save.PromisedPlayerId);
                ActorState actor = promised != null ? Relations.ActorOf(save, promised.Id) : null;
                if (!lineup.Contains(save.PromisedPlayerId))
                {
                    if (promised != null)
                    {
                        SetMorale(save, promised, MoraleFor(save, promised) - 12);
                        AddMessage(save, promised.Name, "player", promised.Name + " 对被按在替补席不满",
                            "你承诺让他首发，但这场比赛他没有进入首发。他的士气明显下降。");
                    }
                    if (actor != null)
                    {
                        actor.Trust = Math.Max(0, actor.Trust - 18);
                        actor.BrokenPromises++;
                        actor.Level = Math.Max(1, actor.Level + 1);
                        actor.LevelRound = save.CurrentRound;
                        actor.PromisedRound = -1;
                        Relations.Remember(actor, save, "promise_broken", -18, "承诺没有兑现");
                    }
                }
                else if (actor != null)
                {
                    actor.Trust = Math.Min(100, actor.Trust + 10);
                    actor.Comfort = Math.Min(30, actor.Comfort + 8);
                    actor.PromisedRound = -1;
                    Relations.Remember(actor, save, "promise_kept", +10, "你兑现了首发承诺");
                }
                save.PromisedPlayerId = "";
                save.PromiseRound = -1;
            }

            if (league && save.FanSupport <= 25)
                AddMessage(save, "球迷会", "fan", "看台的声音越来越难听",
                    "球迷支持度已经跌到 " + save.FanSupport + "。如果成绩没有起色，主场氛围会继续恶化。");
            else if (league && save.FanSupport >= 85 && hash1(save.FanSupport, fixture.Round))
                AddMessage(save, "球迷会", "fan", "看台正在为你们歌唱",
                    "球迷支持度达到 " + save.FanSupport + "，主场氛围火热，球员也更有动力。");
        }

        /// <summary>连胜/连败事件。以最近 3 场跨赛事战绩为触发条件，里程碑记录避免同一波连胜/连败重复触发。</summary>
        public static void ApplyStreakEvents(World world, SaveGame save, Fixture fixture, string competition,
            string stage, string outcome)
        {
            if (save == null) return;
            int winStreak = CurrentStreak(save, "W");
            int lossStreak = CurrentStreak(save, "L");
            if (winStreak == 0) save.WinStreakMilestone = 0;
            if (lossStreak == 0) save.LossStreakMilestone = 0;

            if (winStreak >= 3)
            {
                MaybeSponsorOffer(world, save);
                if (winStreak >= 4 && save.WinStreakMilestone < 4)
                {
                    save.Confidence = Math.Min(100, save.Confidence + 2);
                    save.Morale = Math.Min(100, save.Morale + 2);
                    AddMessage(save, "董事会", "board", "四连胜：董事会公开表扬",
                        "球队在联赛、杯赛和欧冠近 4 场正式比赛全部取胜。董事会公开肯定教练组的工作，更衣室士气得到提升。");
                    save.WinStreakMilestone = 4;
                }
                if (winStreak >= 5 && save.WinStreakMilestone < 5)
                {
                    save.FanSupport = Math.Min(100, save.FanSupport + 3);
                    save.Morale = Math.Min(100, save.Morale + 2);
                    save.Reputation = Math.Min(100, save.Reputation + 2);
                    AddMessage(save, "球迷会", "fan", "五连胜：看台气氛升温",
                        "五连胜让主场重新热了起来，球迷组织决定在下一场比赛前做一次助威活动。");
                    save.WinStreakMilestone = 5;
                }
                if (winStreak >= 6 && save.WinStreakMilestone < 6)
                {
                    save.Confidence = Math.Min(100, save.Confidence + 2);
                    save.Reputation = Math.Min(100, save.Reputation + 2);
                    AddMessage(save, "董事会", "board", "六连胜：董事会提高评价",
                        "球队已经打出一波六连胜，董事会认为你正在把俱乐部带回正确的轨道。");
                    save.WinStreakMilestone = 6;
                }
            }

            if (lossStreak >= 3)
            {
                if (save.FanBlockSeason != save.Season)
                {
                    TriggerFanBlockade(save,
                        "三连败后，球迷在出发前围住球队大巴，安全部门决定将下一场联赛延期到赛季末补赛。球迷支持度下降，球队需要尽快回应。");
                }
                if (save.LossStreakMilestone < 3)
                {
                    save.Confidence = Math.Max(0, save.Confidence - 1);
                    AddMessage(save, "董事会", "board", "三连败：董事会发出警告",
                        "最近三场正式比赛全部失利。董事会要求教练组立刻止住颓势，否则将重新评估你的帅位。");
                    save.LossStreakMilestone = 3;
                }
                if (lossStreak >= 4 && save.LossStreakMilestone < 4)
                {
                    save.Confidence = Math.Max(0, save.Confidence - 2);
                    save.FanSupport = Math.Max(0, save.FanSupport - 2);
                    save.Morale = Math.Max(0, save.Morale - 3);
                    AddMessage(save, "董事会", "board", "四连败：董事会召开紧急会议",
                        "四连败之后，董事会要求你在下一场比赛前提交改进方案。更衣室和看台的耐心都在下降。");
                    save.LossStreakMilestone = 4;
                }
                if (lossStreak >= 5 && save.LossStreakMilestone < 5)
                {
                    save.Confidence = Math.Max(0, save.Confidence - 3);
                    save.FanSupport = Math.Max(0, save.FanSupport - 3);
                    save.Morale = Math.Max(0, save.Morale - 2);
                    AddMessage(save, "球迷会", "fan", "五连败：看台要求回应",
                        "球迷组织公开要求俱乐部解释球队为何一胜难求。主场氛围正在继续恶化。");
                    save.LossStreakMilestone = 5;
                }
                if (lossStreak >= 6 && save.LossStreakMilestone < 6)
                {
                    save.Confidence = Math.Max(0, save.Confidence - 4);
                    save.Morale = Math.Max(0, save.Morale - 3);
                    AddMessage(save, "董事会", "board", "六连败：董事会最后通牒",
                        "董事会已经无法继续等待。下一场如果仍然没有改善，他们将正式讨论你的去留。");
                    save.LossStreakMilestone = 6;
                }
                if (lossStreak > 6 && save.LossStreakMilestone < lossStreak)
                {
                    save.Confidence = Math.Max(0, save.Confidence - 3);
                    save.FanSupport = Math.Max(0, save.FanSupport - 1);
                    AddMessage(save, "董事会", "board", "连败不止：" + lossStreak + " 连败",
                        "连败已经持续到第 " + lossStreak + " 场，董事会认为球队的处境没有任何改善。");
                    save.LossStreakMilestone = lossStreak;
                }
            }
        }

        /// <summary>球迷围堵大巴：把下一场联赛延期到赛季末。每季只发生一次。</summary>
        private static bool TriggerFanBlockade(SaveGame save, string body)
        {
            if (save == null || save.FanBlockSeason == save.Season) return false;
            Fixture next = Career.NextUserFixture(save);
            if (next == null) return false;
            int oldTotal = Career.TotalRounds(save);
            int newRound = oldTotal + 1;
            next.Round = newRound;
            next.Postponed = true;
            DateTime date = Career.RoundDate(save, Math.Max(1, oldTotal)).AddDays(7);
            next.Date = date.ToString("yyyy-MM-dd");
            while (save.RoundDates.Count < newRound) save.RoundDates.Add(next.Date);
            save.FanBlockSeason = save.Season;
            save.FanSupport = Math.Max(0, save.FanSupport - 5);
            AddMessage(save, "球迷会", "fan", "球迷围堵球队大巴，比赛延期", body);
            return true;
        }

        /// <summary>
        /// 赛季进行到一定阶段后，如果球队深陷降级区且明显低于赛季目标，球迷会围堵大巴。
        /// 和连败事件共用“每季一次”的球迷围堵额度。
        /// </summary>
        public static bool CheckFanCrisis(World world, SaveGame save)
        {
            if (world == null || save == null || save.Sacked) return false;
            if (save.CurrentRound < 8) return false;
            if (save.FanBlockSeason == save.Season) return false;
            List<Team> leagueTeams = world.TeamsByLeague.ContainsKey(save.LeagueId)
                ? world.TeamsByLeague[save.LeagueId] : null;
            if (leagueTeams == null || leagueTeams.Count < 8) return false;
            int teamCount = leagueTeams.Count;
            int position = Career.UserPosition(world, save);
            bool bottomThree = position >= teamCount - 2;
            bool expectedBetter = save.ObjectiveRank <= teamCount - 6;
            bool farBehind = position - save.ObjectiveRank >= 6;
            if (!bottomThree || !expectedBetter || !farBehind) return false;
            string body = "球队赛季目标是" + save.Objective + "，目前却排在联赛第 " + position +
                " 位，深陷降级区。球迷在出发前围住球队大巴，安全部门决定将下一场联赛延期到赛季末补赛。";
            return TriggerFanBlockade(save, body);
        }

        public static bool CheckBoardDismissal(World world, SaveGame save, string reason, string dateText)
        {
            if (save == null) return false;
            if (save.Sacked) return true;
            if (save.Confidence > DismissConfidence) return false;
            save.Sacked = true;
            save.Phase = "sacked";
            save.SackedReason = string.IsNullOrEmpty(reason) ? "董事会信心跌破底线" : reason;
            save.SackedSeason = save.Season;
            save.SackedRound = save.CurrentRound;
            save.SackedDate = TargetDate(save, dateText).ToString("yyyy-MM-dd");
            Team team = world != null ? world.Team(save.TeamId) : null;
            AddMessage(save, "董事会", "board", "董事会决定与你解约",
                "董事会信心降至 " + save.Confidence + "%。" + (team != null ? team.Name + " " : "") +
                "决定立即结束你的执教合同。");
            save.News.Insert(0, "俱乐部宣布与主教练解除合同。");
            return true;
        }

        /* ------------------------------------------------------------------ */
        /* 沟通                                                                */
        /* ------------------------------------------------------------------ */

        public static string BoardAction(World world, SaveGame save, string action)
        {
            Team team = world.Team(save.TeamId);
            if (team == null) return "找不到球队";
            if (action == "budget")
            {
                if (save.BudgetRequestUsedSeason == save.Season) return "本赛季已经申请过一次追加预算。";
                save.BudgetRequestUsedSeason = save.Season;
                int position = Career.UserPosition(world, save);
                if (save.Confidence >= 55 && position <= save.ObjectiveRank + 4)
                {
                    int amount = 15 + Math.Max(0, 8 - position) * 2;
                    save.Budget += amount;
                    AddMessage(save, "董事会", "board", "追加预算获批",
                        "董事会批准了 " + Money(amount) + " 的追加转会预算。用好它。");
                    return "董事会批准追加预算 " + Money(amount) + "。";
                }
                save.Confidence = Math.Max(0, save.Confidence - 2);
                AddMessage(save, "董事会", "board", "追加预算被拒绝",
                    "董事会认为目前的投入已经足够，先拿成绩说话。");
                return "董事会拒绝了追加预算。";
            }
            if (action == "wage")
            {
                if (save.WageRequestUsedSeason == save.Season) return "本赛季已经申请过一次工资帽调整。";
                save.WageRequestUsedSeason = save.Season;
                if (save.Confidence >= 60)
                {
                    save.WageBudget += 12;
                    AddMessage(save, "董事会", "board", "工资帽上调",
                        "董事会同意把工资帽提高 " + Money(12) + "，但要求你控制更衣室。");
                    return "工资帽提高 " + Money(12) + "。";
                }
                AddMessage(save, "董事会", "board", "工资帽申请被拒绝",
                    "董事会认为当前工资结构需要先稳定。");
                return "董事会拒绝了工资帽调整。";
            }
            if (action == "target")
            {
                // 只重申目标，不反复加信心，避免来回点击刷满董事会信任。
                AddMessage(save, "董事会", "board", "关于赛季目标",
                    "董事会重申：" + save.Objective + "。目前排名第 " + Career.UserPosition(world, save) + "。");
                return "董事会重申目标：" + save.Objective + "。";
            }
            if (action == "commit")
            {
                if (save.BoardPromises.Any(p => p.Type == "next_win" && p.Status == "open"))
                    return "你已经承诺过下一轮取胜了。";
                LeagueLife.AddNextWinPromise(save);
                save.Confidence = Math.Min(100, save.Confidence + 1);
                AddMessage(save, "董事会", "board", "你对董事会做出了承诺",
                    "你承诺下一轮联赛取胜。董事会把这条承诺加进了清单。");
                return "你承诺下一轮取胜。董事会记下了这句话。";
            }
            return "董事会没有回应。";
        }

        public static string PlayerAction(World world, SaveGame save, Player player, string action)
        {
            int morale = MoraleFor(save, player);
            Team team = world.Team(save.TeamId);
            ActorState actor = Relations.Ensure(save, player, team);
            if (action != "renew" && actor.LastTalkRound == save.CurrentRound)
                return "这一轮已经和 " + player.Name + " 谈过了，先让他消化一下。";
            if (action == "praise")
            {
                actor.LastTalkRound = save.CurrentRound;
                SetMorale(save, player, morale + 8);
                save.Morale = Math.Min(100, save.Morale + 1);
                actor.Trust = Math.Min(100, actor.Trust + 4);
                Relations.Remember(actor, save, "praise", +4, "你表扬了他");
                return "你表扬了 " + player.Name + "，他的士气提升了。";
            }
            if (action == "criticize")
            {
                actor.LastTalkRound = save.CurrentRound;
                SetMorale(save, player, morale - 6);
                save.Morale = Math.Max(0, save.Morale - 1);
                actor.Trust = Math.Max(0, actor.Trust - 5);
                actor.Respect = Math.Min(100, actor.Respect + 2);
                Relations.Remember(actor, save, "criticize", -5, "你批评了他");
                return "你批评了 " + player.Name + "。他需要证明自己。";
            }
            if (action == "promise")
            {
                actor.LastTalkRound = save.CurrentRound;
                save.PromisedPlayerId = player.Id;
                save.PromiseRound = save.CurrentRound + 1;
                actor.PromisedRound = save.CurrentRound + 1;
                actor.Trust = Math.Min(100, actor.Trust + 6);
                actor.Comfort = Math.Min(30, actor.Comfort + 10);
                SetMorale(save, player, morale + 10);
                Relations.Remember(actor, save, "promise", +6, "你承诺下一场让他首发");
                return "你承诺下一场让 " + player.Name + " 首发。别忘了，说话不算数他记得很清楚。";
            }
            if (action == "comfort" || action == "warn" || action == "mediate")
            {
                return Relations.Talk(world, save, player, action);
            }
            if (action == "renew")
            {
                return RenewContract(world, save, player);
            }
            return "谈话结束。";
        }

        public static void AddMessage(SaveGame save, string from, string role, string subject, string body)
        {
            if (save.Messages.Any(m => m.Subject == subject && m.Season == save.Season && m.Round == save.CurrentRound)) return;
            ClubMessage message = new ClubMessage();
            message.Id = "msg:" + save.Season + ":" + save.CurrentRound + ":" + Hash(subject).ToString();
            message.From = from;
            message.Role = role;
            message.Subject = subject;
            message.Body = body;
            message.Season = save.Season;
            message.Round = save.CurrentRound;
            message.Kind = role;
            save.Messages.Insert(0, message);
            if (save.Messages.Count > 40) save.Messages.RemoveAt(save.Messages.Count - 1);
        }

        /* ------------------------------------------------------------------ */
        /* 谈判细节（从网页版 domain/negotiation.ts 移植）                      */
        /* ------------------------------------------------------------------ */

        private static NegotiationState NewNegotiation(double ask, string seed, bool stubborn)
        {
            Rng rng = new Rng(Hash(seed));
            double factor = Math.Min(0.97, 0.8 + rng.NextDouble() * 0.14 + (stubborn ? 0.04 : 0));
            NegotiationState state = new NegotiationState();
            state.Floor = Math.Round(ask * factor * 10) / 10.0;
            state.Counter = 0;
            state.Rounds = 0;
            state.Dead = false;
            return state;
        }

        private static string EvaluateOffer(NegotiationState state, double ask, double offer, out NegotiationState next)
        {
            next = new NegotiationState();
            next.Floor = state.Floor; next.Counter = state.Counter; next.Rounds = state.Rounds; next.Dead = state.Dead;
            next.FromTeamId = state.FromTeamId;
            if (state.Dead) return "reject";
            if (offer >= ask || (next.Counter > 0 && offer >= next.Counter))
            {
                return "accept";
            }
            if (offer >= ask * 0.97) return "accept";
            if (offer >= next.Floor)
            {
                next.Rounds++;
                double ratio = Math.Max(0.12, 0.6 - next.Rounds * 0.18);
                double proposed = Math.Max(next.Floor, Math.Round((next.Floor + (ask - next.Floor) * ratio) * 10) / 10.0);
                next.Counter = next.Counter > 0 ? Math.Min(next.Counter, proposed) : proposed;
                if (offer >= next.Counter) return "accept";
                if (next.Rounds >= 3) { next.Dead = true; return "reject"; }
                return "counter";
            }
            if (offer >= next.Floor * 0.92)
            {
                next.Rounds++;
                next.Counter = Math.Round(next.Floor * 1.02 * 10) / 10.0;
                return "counter";
            }
            next.Dead = true;
            return "reject";
        }

        /* ------------------------------------------------------------------ */
        /* 工具                                                                */
        /* ------------------------------------------------------------------ */

        private static void RemoveFromAdditions(SaveGame save, string playerId)
        {
            foreach (List<Player> list in save.WorldAdditions.Values)
                list.RemoveAll(p => p.Id == playerId);
        }

        public static int Hash(string text)
        {
            unchecked
            {
                int hash = 23;
                foreach (char c in text) hash = hash * 31 + c;
                return hash & 0x7FFFFFFF;
            }
        }

        private static bool hash1(int fanSupport, int round)
        {
            return ((fanSupport * 17 + round * 13) & 3) == 0;
        }
    }
}
