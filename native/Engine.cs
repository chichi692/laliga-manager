using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    /* ------------------------------------------------------------------ */
    /* 确定性随机数                                                        */
    /* ------------------------------------------------------------------ */

    public class Rng
    {
        private uint state;

        public Rng(int seed)
        {
            state = (uint)(seed == 0 ? 2463534242L : (long)seed);
            for (int i = 0; i < 4; i++) NextDouble();
        }

        public double NextDouble()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x7FFFFFFF) / 2147483648.0;
        }

        public int Next(int max)
        {
            if (max <= 0) return 0;
            return Math.Min(max - 1, (int)(NextDouble() * max));
        }

        public bool Chance(double probability)
        {
            return NextDouble() < probability;
        }
    }

    /* ------------------------------------------------------------------ */
    /* 球队评分                                                            */
    /* ------------------------------------------------------------------ */

    public class TeamRating
    {
        public double Attack;
        public double Defense;
        public double Goalkeeper;
        public double Control;
    }

    public class TacticalMods
    {
        public double Attack = 1;
        public double Defense = 1;
        public double Control = 1;
        public double Chance = 1;
        public double Xg = 1;
        public double Cross = 1;
        public double Counter = 1;
    }

    public static class Engine
    {
        private static readonly string[] AttackKeys = { "finishing", "technique", "passing", "pace", "vision", "positioning" };
        private static readonly double[] AttackWeights = { 30, 15, 15, 15, 15, 10 };

        private static readonly string[] DefenseKeys = { "defending", "positioning", "strength", "decisions", "pace", "stamina" };
        private static readonly double[] DefenseWeights = { 30, 20, 15, 15, 10, 10 };

        private static readonly string[] ControlKeys = { "passing", "vision", "technique", "stamina", "decisions" };
        private static readonly double[] ControlWeights = { 30, 25, 15, 15, 15 };

        public static double Fit(string slot, string actual)
        {
            return Positions.Fit(slot, actual);
        }

        public static TacticalMods Mods(Tactics tactics)
        {
            double press = Center(tactics.Pressing);
            double line = Center(tactics.LineHeight);
            double tempo = Center(tactics.Tempo);
            double width = Center(tactics.Width);
            bool shortPass = tactics.Passing == "short";
            bool longPass = tactics.Passing == "long";

            TacticalMods mods = new TacticalMods();
            mods.Attack = 1 + 0.06 * line + 0.02 * tempo + (longPass ? 0.02 : 0);
            mods.Defense = 1 - 0.07 * line - 0.05 * press + (shortPass ? 0.02 : 0);
            mods.Control = 1 + (shortPass ? 0.05 : longPass ? -0.05 : 0) - 0.02 * press;
            mods.Chance = 1 + 0.09 * press + 0.05 * tempo + (longPass ? 0.04 : shortPass ? -0.04 : 0);
            mods.Xg = 1 - 0.07 * tempo + (shortPass ? 0.02 : longPass ? -0.02 : 0);
            mods.Cross = 1 + 0.35 * width;
            mods.Counter = 1 + 0.35 * line;

            switch (tactics.Formation)
            {
                case "4-4-2":
                    mods.Cross *= 1.12; mods.Control *= 0.97; mods.Defense *= 0.98; break;
                case "4-2-3-1":
                    mods.Control *= 1.06; mods.Counter *= 0.94; mods.Attack *= 0.94; break;
                case "3-5-2":
                    mods.Control *= 1.04; mods.Defense *= 0.96; mods.Cross *= 1.06; break;
            }
            return mods;
        }

        private static double Center(int value)
        {
            return Math.Max(-1, Math.Min(1, (value - 50) / 50.0));
        }

        public static List<Player> PickBestXI(Team team, Tactics tactics)
        {
            return PickBestXI(team.Players, Formations.Slots(tactics.Formation));
        }

        public static List<Player> PickBestXI(List<Player> players, string[] slots)
        {
            List<Player> xi = new List<Player>();
            HashSet<string> used = new HashSet<string>();

            foreach (string slot in slots)
            {
                Player best = null;
                double bestScore = -1;
                foreach (Player player in players)
                {
                    if (used.Contains(player.Id)) continue;
                    double score = player.Overall * Fit(slot, player.Position);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = player;
                    }
                }
                if (best != null)
                {
                    used.Add(best.Id);
                    xi.Add(best);
                }
            }

            foreach (Player player in players.OrderByDescending(p => p.Overall))
            {
                if (xi.Count >= slots.Length) break;
                if (used.Contains(player.Id)) continue;
                used.Add(player.Id);
                xi.Add(player);
            }
            return xi;
        }

        public static List<Player> ResolveXI(Team team, List<string> lineup, Tactics tactics)
        {
            string[] slots = Formations.Slots(tactics.Formation);
            List<Player> xi = new List<Player>();
            HashSet<string> used = new HashSet<string>();

            if (lineup != null)
            {
                foreach (string id in lineup)
                {
                    Player player = team.Players.FirstOrDefault(p => p.Id == id);
                    if (player == null || used.Contains(player.Id)) continue;
                    xi.Add(player);
                    used.Add(player.Id);
                    if (xi.Count >= slots.Length) break;
                }
            }

            if (xi.Count < slots.Length)
            {
                for (int i = xi.Count; i < slots.Length; i++)
                {
                    Player best = null;
                    double bestScore = -1;
                    foreach (Player player in team.Players)
                    {
                        if (used.Contains(player.Id)) continue;
                        double score = player.Overall * Fit(slots[i], player.Position);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = player;
                        }
                    }
                    if (best == null) break;
                    xi.Add(best);
                    used.Add(best.Id);
                }
            }
            return xi;
        }

        public static string RoleFor(Player player)
        {
            if (player == null) return "";
            if (player.Position == "GK") return "门将";
            if (player.Position == "CB")
                return player.Attributes.Passing >= 75 ? "出球中卫" : "中卫";
            if (player.Position == "LB" || player.Position == "RB")
                return player.Attributes.Pace >= 78 ? "翼卫" : "边后卫";
            if (player.Position == "DM")
                return player.Attributes.Passing >= 78 ? "组织后腰" : "后腰";
            if (player.Position == "CM")
                return player.Attributes.Stamina >= 78 ? "B2B 中场" : "中场";
            if (player.Position == "AM") return "前腰";
            if (player.Position == "LW" || player.Position == "RW")
                return player.Attributes.Finishing >= 78 ? "内切边锋" : "边锋";
            if (player.Attributes.Finishing >= 82) return "抢点前锋";
            if (player.Attributes.Strength >= 80) return "支点中锋";
            return "中锋";
        }

        private static double RoleAttackBonus(List<Player> xi)
        {
            double bonus = 0;
            foreach (Player p in xi)
            {
                if (p.Position == "ST" && p.Attributes.Finishing >= 82) bonus += 0.01;
                else if ((p.Position == "LW" || p.Position == "RW") && p.Attributes.Finishing >= 78) bonus += 0.008;
                else if (p.Position == "AM" && p.Attributes.Vision >= 80) bonus += 0.008;
            }
            return Math.Min(0.035, bonus);
        }

        private static double RoleDefenseBonus(List<Player> xi)
        {
            double bonus = 0;
            foreach (Player p in xi)
            {
                if (p.Position == "CB" && p.Attributes.Defending >= 82) bonus += 0.01;
                else if (p.Position == "DM" && p.Attributes.Defending >= 78) bonus += 0.008;
            }
            return Math.Min(0.03, bonus);
        }

        private static double RoleControlBonus(List<Player> xi)
        {
            double bonus = 0;
            foreach (Player p in xi)
            {
                if (p.Position == "CM" && p.Attributes.Passing >= 80) bonus += 0.008;
                else if (p.Position == "AM" && p.Attributes.Vision >= 80) bonus += 0.008;
            }
            return Math.Min(0.028, bonus);
        }

        public static TeamRating RateXI(List<Player> xi, Tactics tactics)
        {
            TacticalMods mods = Mods(tactics);
            string[] slots = Formations.Slots(tactics.Formation);
            List<double> fits = new List<double>();
            for (int i = 0; i < xi.Count; i++)
                fits.Add(Fit(slots[Math.Min(i, slots.Length - 1)], xi[i].Position));

            Player keeper = null;
            double keeperFit = 1;
            List<Player> outfield = new List<Player>();
            List<double> outfieldFits = new List<double>();

            for (int i = 0; i < xi.Count; i++)
            {
                if (slots.Length > i && slots[i] == "GK")
                {
                    keeper = xi[i];
                    keeperFit = fits[i];
                }
                else
                {
                    outfield.Add(xi[i]);
                    outfieldFits.Add(fits[i]);
                }
            }

            double defense = AverageBy(outfield, DefenseKeys, DefenseWeights, outfieldFits);
            double gk = keeper != null ? keeper.Overall * keeperFit : 55;

            TeamRating rating = new TeamRating();
            rating.Attack = AverageBy(outfield, AttackKeys, AttackWeights, outfieldFits) * mods.Attack * (1 + RoleAttackBonus(xi));
            rating.Defense = (defense * 0.85 + gk * 0.15) * mods.Defense * (1 + RoleDefenseBonus(xi));
            rating.Goalkeeper = gk;
            rating.Control = AverageBy(outfield, ControlKeys, ControlWeights, outfieldFits) * mods.Control * (1 + RoleControlBonus(xi));
            return rating;
        }

        public static TeamRating RateTeam(Team team, Tactics tactics)
        {
            return RateXI(PickBestXI(team, tactics), tactics);
        }

        private static double AverageBy(List<Player> players, string[] keys, double[] weights, List<double> fits)
        {
            if (players.Count == 0) return 55;
            double sum = 0;
            int index = 0;
            foreach (Player player in players)
            {
                double value = 0;
                double total = 0;
                for (int i = 0; i < keys.Length; i++)
                {
                    value += player.Attributes.Get(keys[i]) * weights[i];
                    total += weights[i];
                }
                sum += (value / total) * (index < fits.Count ? fits[index] : 1);
                index++;
            }
            return sum / Math.Max(1, players.Count);
        }

        /* ------------------------------------------------------------------ */
        /* 赛程与积分榜                                                        */
        /* ------------------------------------------------------------------ */

        public static List<Fixture> BuildSchedule(List<string> teamIds, List<string> dates)
        {
            List<string> ids = new List<string>(teamIds);
            if (ids.Count % 2 != 0) ids.Add("__bye__");

            string fixedTeam = ids[0];
            List<string> rotating = ids.Skip(1).ToList();
            int half = ids.Count / 2;
            List<List<string[]>> first = new List<List<string[]>>();

            for (int r = 0; r < ids.Count - 1; r++)
            {
                List<string[]> round = new List<string[]>();
                string[] firstPair = new string[] { fixedTeam, rotating[0] };
                round.Add(r % 2 == 0 ? firstPair : new string[] { firstPair[1], firstPair[0] });

                for (int i = 1; i < half; i++)
                {
                    string a = rotating[i];
                    string b = rotating[rotating.Count - i];
                    round.Add((r + i) % 2 == 0 ? new string[] { a, b } : new string[] { b, a });
                }
                first.Add(round);
                rotating.Insert(0, rotating[rotating.Count - 1]);
                rotating.RemoveAt(rotating.Count - 1);
            }

            List<Fixture> fixtures = new List<Fixture>();
            int roundNumber = 1;
            foreach (List<string[]> round in first)
            {
                foreach (string[] pair in round)
                {
                    if (pair[0] == "__bye__" || pair[1] == "__bye__") continue;
                    fixtures.Add(new Fixture
                    {
                        Round = roundNumber,
                        HomeId = pair[0],
                        AwayId = pair[1],
                        HomeGoals = 0,
                        AwayGoals = 0,
                        Played = false,
                        Date = roundNumber <= dates.Count ? dates[roundNumber - 1] : ""
                    });
                }
                roundNumber++;
            }
            foreach (List<string[]> round in first)
            {
                foreach (string[] pair in round)
                {
                    if (pair[0] == "__bye__" || pair[1] == "__bye__") continue;
                    fixtures.Add(new Fixture
                    {
                        Round = roundNumber,
                        HomeId = pair[1],
                        AwayId = pair[0],
                        HomeGoals = 0,
                        AwayGoals = 0,
                        Played = false,
                        Date = roundNumber <= dates.Count ? dates[roundNumber - 1] : ""
                    });
                }
                roundNumber++;
            }
            return fixtures;
        }

        public static List<TableRow> BuildTable(World world, SaveGame save)
        {
            Dictionary<string, TableRow> rows = new Dictionary<string, TableRow>();
            foreach (Team team in world.TeamsByLeague[save.LeagueId])
                rows[team.Id] = new TableRow { TeamId = team.Id };

            bool anyPlayed = save.Fixtures.Any(f => f.Played);
            if (!anyPlayed)
            {
                return world.TeamsByLeague[save.LeagueId]
                    .OrderByDescending(t => t.Strength)
                    .Select(t => rows[t.Id]).ToList();
            }

            foreach (Fixture fixture in save.Fixtures)
            {
                if (!fixture.Played) continue;
                TableRow home = rows[fixture.HomeId];
                TableRow away = rows[fixture.AwayId];
                home.Played++; away.Played++;
                home.GoalsFor += fixture.HomeGoals; home.GoalsAgainst += fixture.AwayGoals;
                away.GoalsFor += fixture.AwayGoals; away.GoalsAgainst += fixture.HomeGoals;

                if (fixture.HomeGoals > fixture.AwayGoals)
                {
                    home.Won++; home.Points += 3; away.Lost++;
                }
                else if (fixture.HomeGoals < fixture.AwayGoals)
                {
                    away.Won++; away.Points += 3; home.Lost++;
                }
                else
                {
                    home.Drawn++; away.Drawn++; home.Points++; away.Points++;
                }
            }
            return SortTable(rows.Values.ToList());
        }

        public static List<TableRow> SortTable(List<TableRow> rows)
        {
            return rows.OrderByDescending(r => r.Points)
                .ThenByDescending(r => r.GoalDifference)
                .ThenByDescending(r => r.GoalsFor)
                .ThenBy(r => r.TeamId).ToList();
        }

        public static List<string> RecentForm(World world, SaveGame save, string teamId, int count)
        {
            List<string> form = new List<string>();
            List<Fixture> played = save.Fixtures.Where(f => f.Played && f.Involves(teamId))
                .OrderByDescending(f => f.Round).Take(count).ToList();
            played.Reverse();
            foreach (Fixture fixture in played)
            {
                bool home = fixture.HomeId == teamId;
                int gf = home ? fixture.HomeGoals : fixture.AwayGoals;
                int ga = home ? fixture.AwayGoals : fixture.HomeGoals;
                form.Add(gf > ga ? "W" : gf == ga ? "D" : "L");
            }
            return form;
        }
    }

    /* ------------------------------------------------------------------ */
    /* 生涯                                                                */
    /* ------------------------------------------------------------------ */

    public static class Career
    {
        public static readonly Dictionary<string, string> LeagueStartDate = new Dictionary<string, string>
        {
            { "pl", "2026-08-15" },
            { "laliga", "2026-08-15" },
            { "seriea", "2026-08-22" },
            { "bundesliga", "2026-08-22" },
            { "ligue1", "2026-08-15" },
            { "pl2", "2026-08-08" },
            { "laliga2", "2026-08-08" },
            { "seriea2", "2026-08-15" },
            { "bundesliga2", "2026-08-15" },
            { "ligue12", "2026-08-08" }
        };

        public static SaveGame NewCareer(World world, string leagueId, string teamId)
        {
            SaveGame save = new SaveGame();
            save.Version = 5;
            save.Season = 2026;
            save.LeagueId = leagueId;
            save.TeamId = teamId;
            save.StartDate = LeagueStartDate.ContainsKey(leagueId) ? LeagueStartDate[leagueId] : "2026-08-15";
            save.CurrentDate = save.StartDate;
            save.Tactics = new Tactics();
            save.Confidence = 60;
            save.FanSupport = 60;
            save.Reputation = 50;
            save.Budget = ClubEngine.FinanceBudget(world.Team(teamId));
            save.FirstSeason = true;
            BuildSeason(world, save);
            ClubEngine.InitializeCareer(world, save, true);
            EuropeEngine.Build(world, save);
            CupEngine.Build(world, save);
            SeasonCalendar.ApplySeason(save);
            LeagueLife.EnsureSeason(world, save);
            DailyEvents.Reset(world, save);
            save.News.Insert(0, ClubEngine.MediaOutlet(save) + "：新赛季前瞻——" +
                world.Team(teamId).Short + " 的目标是" + save.Objective + "，转会和青训将决定这个赛季的上限。");
            save.News.Insert(0, "转会市场：夏窗已经开启，各队开始评估阵容短板。你的每一次报价都会被媒体记录。");
            return save;
        }

        public static void BuildSeason(World world, SaveGame save)
        {
            List<Team> leagueTeams = world.TeamsByLeague[save.LeagueId];
            List<string> ids = leagueTeams.Select(t => t.Id).ToList();
            save.RoundDates = BuildRoundDates(save.StartDate, ids.Count * 2 - 2, save.LeagueId);
            save.Fixtures = Engine.BuildSchedule(ids, save.RoundDates);
            save.CurrentRound = 0;
            save.Phase = "season";
            save.InternationalRound = 0;
            save.InternationalDuty = new List<InternationalCallup>();
            save.InternationalLines = new List<string>();
            save.Results = new List<ResultRecord>();
            save.FormResults = new List<ResultRecord>();
            save.WinStreakMilestone = 0;
            save.LossStreakMilestone = 0;
            save.SeasonAppearances = new Dictionary<string, int>();
            save.Scorers = new Dictionary<string, int>();
            save.Assists = new Dictionary<string, int>();
            save.YellowCards = new Dictionary<string, int>();
            save.RedCards = new Dictionary<string, int>();
            save.CleanSheets = new Dictionary<string, int>();
            save.Lineup = Engine.PickBestXI(world.Team(save.TeamId), save.Tactics).Select(p => p.Id).ToList();
            Team financeTeam = world.Team(save.TeamId);
            save.TvRevenue = 30 + (financeTeam != null ? financeTeam.Strength : 70);
            save.TransferSpend = 0;
            save.TransferIncome = 0;
            save.AgentFees = 0;
            save.SigningBonuses = 0;
            save.SponsorIncome = 0;
            DetermineObjective(world, save);
            save.News.Insert(0, "新赛季开始。董事会目标：" + save.Objective + "。");
        }

        public static string RoundNote(int round)
        {
            if (InternationalEngine.IsWindowRound(round)) return InternationalEngine.WindowName(round);
            if (SeasonCalendar.IsMidweekLeagueRound(round)) return "周中轮次";
            return "";
        }

        public static string RoundNote(SaveGame save, int round)
        {
            if (round > 38) return "补赛";
            string note = RoundNote(round);
            if (note.Length > 0) return note;
            DateTime date = RoundDate(save, round);
            bool english = save.LeagueId == "pl" || save.LeagueId == "pl2";
            if (english)
            {
                if (date.Month == 12 && date.Day >= 24) return "节礼日赛程";
                if (date.Month == 1 && date.Day <= 3) return "新年赛程";
                return "";
            }
            if (round > 1 && (date.Date - RoundDate(save, round - 1)).TotalDays >= 12) return "冬歇期后复赛";
            return "";
        }

        public static List<string> BuildRoundDates(string startDate, int roundCount)
        {
            return BuildRoundDates(startDate, roundCount, "");
        }

        /// <summary>
        /// 联赛基准赛程：默认每周六一场，穿插国际比赛日、冬歇期和若干个周中轮次；
        /// 英超保留节礼日连轴转，其余联赛在 12 月下旬歇两周。
        /// </summary>
        public static List<string> BuildRoundDates(string startDate, int roundCount, string leagueId)
        {
            DateTime start;
            if (!DateTime.TryParse(startDate, out start)) start = new DateTime(2026, 8, 16);
            bool english = leagueId == "pl" || leagueId == "pl2";
            List<string> dates = new List<string>();
            DateTime cursor = start;
            DateTime lastDate = DateTime.MinValue;
            for (int i = 0; i < roundCount; i++)
            {
                int round = i + 1;
                // 三个国际比赛日窗口：第 5/13/27 轮之前多停一周。
                if (i == 4 || i == 8 || i == 12 || i == 26) cursor = cursor.AddDays(7);
                // 冬歇期：英超照常踢节礼日，其他联赛歇两周。
                if (!english && cursor.Month == 12 && cursor.Day >= 20) cursor = cursor.AddDays(14);
                // 周中轮次：把这一周的联赛提前到周三，周六再踢下一轮。
                bool shifted = SeasonCalendar.IsMidweekLeagueRound(round);
                if (shifted) cursor = cursor.AddDays(-3);

                // 任何一轮都不允许和上一轮只隔一两天（节礼日连轴时尤其重要）。
                DateTime date = cursor;
                if (lastDate != DateTime.MinValue && (date.Date - lastDate.Date).TotalDays < 3)
                {
                    date = cursor.AddDays(3);
                    shifted = false;
                }

                dates.Add(date.ToString("yyyy-MM-dd"));
                lastDate = date;

                DateTime next;
                if (english && date.Month == 12 && date.Day == 26) next = date.AddDays(4);
                else if (english && date.Month == 12 && date.Day == 30) next = date.AddDays(3);
                else if (shifted) next = date.AddDays(3);
                else next = date.AddDays(7);
                if ((next.Date - date.Date).TotalDays < 3) next = date.AddDays(3);
                cursor = next;
            }
            return dates;
        }

        public static void DetermineObjective(World world, SaveGame save)
        {
            if (save.LeagueId.EndsWith("2"))
            {
                save.Objective = "完成升级";
                save.ObjectiveRank = 3;
                return;
            }
            List<Team> leagueTeams = world.TeamsByLeague[save.LeagueId].OrderByDescending(t => t.Strength).ToList();
            int rank = leagueTeams.FindIndex(t => t.Id == save.TeamId) + 1;
            if (rank <= 3) { save.Objective = "争夺冠军"; save.ObjectiveRank = 1; }
            else if (rank <= 6) { save.Objective = "跻身前四"; save.ObjectiveRank = 4; }
            else if (rank <= 10) { save.Objective = "进入上半区"; save.ObjectiveRank = 8; }
            else if (rank <= 15) { save.Objective = "稳居中游"; save.ObjectiveRank = 12; }
            else { save.Objective = "完成保级"; save.ObjectiveRank = leagueTeams.Count - 3; }
        }

        public static Fixture UserFixture(SaveGame save, int round)
        {
            return save.Fixtures.FirstOrDefault(f => f.Round == round && f.Involves(save.TeamId));
        }

        public static Fixture NextUserFixture(SaveGame save)
        {
            return save.Fixtures.Where(f => f.Involves(save.TeamId) && !f.Played)
                .OrderBy(f => f.Round).FirstOrDefault();
        }

        /// <summary>
        /// 玩家真正下一场正式比赛：联赛、国内杯赛、欧冠按日期合并排序。
        /// 这样杯赛/欧冠不能再绕过更早的联赛，联赛也不能先踢后面的轮次。
        /// </summary>
        public static UserMatchInfo NextUserMatch(World world, SaveGame save)
        {
            if (world == null || save == null || save.Sacked) return null;
            UserMatchInfo best = null;

            Fixture league = NextUserFixture(save);
            if (league != null)
            {
                string stage = "第 " + league.Round + " 轮" + (league.Postponed ? " · 补赛" : "");
                best = MakeUserMatch(save, "联赛", stage, league);
            }

            Fixture cup = CupEngine.UserFixture(world, save);
            if (cup != null)
            {
                string stage = cup.Round >= 0 && cup.Round < CupEngine.StageNames.Length
                    ? CupEngine.StageNames[cup.Round] : "杯赛";
                if (cup.Replay) stage += "重赛";
                best = EarlierUserMatch(best, MakeUserMatch(save, "国内杯赛", stage, cup));
            }

            Fixture europe = EuropeEngine.UserFixture(world, save);
            if (europe != null)
            {
                bool leaguePhase = save.Europe != null && save.Europe.Fixtures != null &&
                    save.Europe.Fixtures.Contains(europe);
                string stage = leaguePhase ? "联赛阶段第 " + europe.Round + " 轮" : EuropeEngine.StageLabel(europe.Round);
                best = EarlierUserMatch(best, MakeUserMatch(save, "欧冠", stage, europe));
            }
            return best;
        }

        private static UserMatchInfo MakeUserMatch(SaveGame save, string competition, string stage, Fixture fixture)
        {
            UserMatchInfo info = new UserMatchInfo();
            info.Competition = competition;
            info.Stage = stage;
            info.Fixture = fixture;
            info.Date = FixtureDate(save, fixture).ToString("yyyy-MM-dd");
            return info;
        }

        private static UserMatchInfo EarlierUserMatch(UserMatchInfo left, UserMatchInfo right)
        {
            if (left == null) return right;
            if (right == null) return left;
            DateTime leftDate, rightDate;
            if (!DateTime.TryParse(left.Date, out leftDate)) leftDate = DateTime.MaxValue;
            if (!DateTime.TryParse(right.Date, out rightDate)) rightDate = DateTime.MaxValue;
            if (rightDate < leftDate) return right;
            if (rightDate > leftDate) return left;
            int leftOrder = left.IsLeague ? 0 : left.IsCup ? 1 : 2;
            int rightOrder = right.IsLeague ? 0 : right.IsCup ? 1 : 2;
            return rightOrder < leftOrder ? right : left;
        }

        public static int TotalRounds(SaveGame save)
        {
            if (save.Fixtures.Count == 0) return 0;
            return save.Fixtures.Max(f => f.Round);
        }

        public static string RoundLabel(SaveGame save)
        {
            if (save.Sacked) return "合同终止";
            int total = TotalRounds(save);
            if (save.Phase == "finished" || SeasonFullyComplete(save)) return "赛季结束";
            if (total > 0 && save.CurrentRound >= total) return "杯赛/欧冠阶段";
            return "第 " + (save.CurrentRound + 1) + " / " + total + " 轮";
        }

        public static bool SeasonComplete(SaveGame save)
        {
            return save.Fixtures.All(f => f.Played);
        }

        /// <summary>
        /// 联赛、国内杯赛和欧冠都结束后，才算整个赛季完成。
        /// 玩家未参加欧冠时不要求欧冠结束；已出局或未参赛的赛事由引擎模拟收尾。
        /// </summary>
        public static bool SeasonFullyComplete(SaveGame save)
        {
            if (save == null || !SeasonComplete(save)) return false;
            if (save.Cup != null && save.Cup.Active && !save.Cup.Finished) return false;
            if (save.Europe != null && save.Europe.Active && !save.Europe.Finished) return false;
            return true;
        }

        /// <summary>联赛完成但杯赛/欧冠还没踢完时，赛季不能标记为结束。</summary>
        public static void RefreshPhase(SaveGame save)
        {
            if (save == null || save.Sacked) return;
            if (SeasonFullyComplete(save)) save.Phase = "finished";
            else if (save.Phase == "finished") save.Phase = "season";
        }

        public static DateTime RoundDate(SaveGame save, int round)
        {
            // 18 队联赛只有 34 轮，但杯赛/欧冠锚点会用到第 35-38 轮。
            // 超出范围时从最后一轮按 7 天向后推算，绝对不能退回 DateTime.Today。
            DateTime fallback;
            if (save == null) return new DateTime(2026, 8, 15);
            if (!DateTime.TryParse(save.StartDate, out fallback)) fallback = new DateTime(2026, 8, 15);
            if (save.RoundDates == null || save.RoundDates.Count == 0) return fallback;
            if (round < 1) round = 1;
            DateTime result;
            if (round <= save.RoundDates.Count && DateTime.TryParse(save.RoundDates[round - 1], out result))
                return result;
            DateTime last;
            if (!DateTime.TryParse(save.RoundDates[save.RoundDates.Count - 1], out last)) last = fallback;
            int extra = Math.Max(0, round - save.RoundDates.Count);
            return last.AddDays(7 * extra);
        }

        /// <summary>比赛的实际日期：优先用赛程上的日期（可能因为杯赛/欧战改期），否则退回轮次基准日。</summary>
        public static DateTime FixtureDate(SaveGame save, Fixture fixture)
        {
            DateTime date;
            if (fixture != null && !string.IsNullOrEmpty(fixture.Date) && DateTime.TryParse(fixture.Date, out date))
                return date;
            return RoundDate(save, fixture != null ? Math.Max(1, fixture.Round) : 1);
        }

        public static MatchResultData PlayQuick(World world, Team home, Team away, Tactics homeTactics, Tactics awayTactics, int seed,
            List<string> homeLineup = null, List<string> awayLineup = null, int homeSupport = 60, int controlledMorale = 60)
        {
            MatchState state = new MatchState(home, away, homeTactics, awayTactics,
                homeLineup != null ? homeLineup : Engine.PickBestXI(home, homeTactics).Select(p => p.Id).ToList(),
                awayLineup != null ? awayLineup : Engine.PickBestXI(away, awayTactics).Select(p => p.Id).ToList(),
                seed, false, null, homeSupport);
            state.ControlledMorale = controlledMorale;
            state.PlayMinutes(state.LastMinute);
            return state.FinishMatch();
        }

        public static void SimulateRound(World world, SaveGame save, MatchResultData userResult, Fixture userFixture)
        {
            if (save != null && save.Sacked) return;
            int round = userFixture.Round;
            SeasonCalendar.RefreshRound(save, round);
            ClubEngine.AdvanceDate(save, userFixture.Date);
            InternationalEngine.EndWindow(world, save, round);
            HashSet<string> suspendedBefore = ClubEngine.SuspensionSnapshot(save);
            ClubEngine.StartRound(world, save);
            // 可能因为延期/补赛留下更早轮次的未赛场次，这里一并补完。
            foreach (Fixture fixture in save.Fixtures.Where(f => f.Round <= round && !f.Played).OrderBy(f => f.Round).ToList())
            {
                if (fixture == userFixture)
                {
                    ApplyResult(world, save, fixture, userResult);
                    continue;
                }
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                int seed = SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
                Tactics homeTactics = AiTactics(home, seed);
                Tactics awayTactics = AiTactics(away, seed + 17);
                Team simHome = ClubEngine.PrepareTeam(save, home, fixture.Date);
                Team simAway = ClubEngine.PrepareTeam(save, away, fixture.Date);
                MatchResultData result = PlayQuick(world, simHome, simAway, homeTactics, awayTactics, seed,
                    ClubEngine.MatchLineup(save, home, homeTactics, fixture.Date),
                    ClubEngine.MatchLineup(save, away, awayTactics, fixture.Date));
                ApplyResult(world, save, fixture, result);
            }
            ClubEngine.AgeRoundSuspensions(save, suspendedBefore);
            Newsroom.BuildRoundReview(world, save, round);
            save.CurrentRound = Math.Max(save.CurrentRound, round);
            ClubEngine.CheckFanCrisis(world, save);
            RefreshPhase(save);
            ClubEngine.AfterRound(world, save, userResult, userFixture);
            SeasonCalendar.RefreshRound(save, round + 1);
            InternationalEngine.BeginWindow(world, save, round + 1);
            ClubEngine.AdvanceScouts(save);
            ClubEngine.MaybeTransferInquiry(world, save);
            ClubEngine.UpdatePlayingTime(world, save);
            LeagueLife.Weekly(world, save);
            DailyEvents.Advance(world, save);
            ClubEngine.SimulateAiTransfers(world, save);
            if (save.LastFormation == save.Tactics.Formation) save.TacticalFamiliarity = Math.Min(100, save.TacticalFamiliarity + 1);
            else { save.TacticalFamiliarity = Math.Max(30, save.TacticalFamiliarity - 5); save.LastFormation = save.Tactics.Formation; }
            save.News.Insert(0, "第 " + round + " 轮结束。");
            if (save.News.Count > 30) save.News.RemoveRange(30, save.News.Count - 30);
        }

        public static void ApplyResult(World world, SaveGame save, Fixture fixture, MatchResultData result)
        {
            fixture.Played = true;
            fixture.HomeGoals = result.HomeGoals;
            fixture.AwayGoals = result.AwayGoals;

            foreach (MatchEvent ev in result.Events)
            {
                if (ev.Type == "goal" && !string.IsNullOrEmpty(ev.PlayerId))
                {
                    int goals;
                    save.Scorers.TryGetValue(ev.PlayerId, out goals);
                    save.Scorers[ev.PlayerId] = goals + 1;
                    if (!string.IsNullOrEmpty(ev.AssistId))
                    {
                        int assists;
                        save.Assists.TryGetValue(ev.AssistId, out assists);
                        save.Assists[ev.AssistId] = assists + 1;
                    }
                }
                else if (ev.Type == "card" && !string.IsNullOrEmpty(ev.PlayerId))
                {
                    int cards;
                    save.YellowCards.TryGetValue(ev.PlayerId, out cards);
                    save.YellowCards[ev.PlayerId] = cards + 1;
                }
                else if (ev.Type == "red" && !string.IsNullOrEmpty(ev.PlayerId))
                {
                    int reds;
                    save.RedCards.TryGetValue(ev.PlayerId, out reds);
                    save.RedCards[ev.PlayerId] = reds + 1;
                }
            }
            if (result.AwayGoals == 0)
            {
                int sheets;
                save.CleanSheets.TryGetValue(fixture.HomeId, out sheets);
                save.CleanSheets[fixture.HomeId] = sheets + 1;
            }
            if (result.HomeGoals == 0)
            {
                int sheets;
                save.CleanSheets.TryGetValue(fixture.AwayId, out sheets);
                save.CleanSheets[fixture.AwayId] = sheets + 1;
            }
            Team homeTeam = world.Team(fixture.HomeId);
            Team awayTeam = world.Team(fixture.AwayId);
            ClubEngine.ApplyMatchLoad(save, homeTeam, result.HomeAppeared, result, fixture.HomeId, fixture.HomeId == save.TeamId, fixture.Date);
            ClubEngine.ApplyMatchLoad(save, awayTeam, result.AwayAppeared, result, fixture.AwayId, fixture.AwayId == save.TeamId, fixture.Date);

            bool userHome = fixture.HomeId == save.TeamId;
            if (fixture.Involves(save.TeamId))
                save.LastLineup = new List<string>(userHome ? result.HomeStarted : result.AwayStarted);
            if (fixture.Involves(save.TeamId))
            {
                int gf = userHome ? result.HomeGoals : result.AwayGoals;
                int ga = userHome ? result.AwayGoals : result.HomeGoals;
                save.Results.Insert(0, new ResultRecord
                {
                    Round = fixture.Round,
                    OpponentId = userHome ? fixture.AwayId : fixture.HomeId,
                    Home = userHome,
                    GoalsFor = gf,
                    GoalsAgainst = ga,
                    Date = fixture.Date,
                    Competition = "联赛",
                    Stage = "第 " + fixture.Round + " 轮",
                    Outcome = gf > ga ? "W" : gf == ga ? "D" : "L"
                });
                if (save.Results.Count > 20) save.Results.RemoveAt(save.Results.Count - 1);

                string opponent = world.Team(userHome ? fixture.AwayId : fixture.HomeId).Short;
                string score = gf + "-" + ga;
                save.News.Insert(0, (userHome ? "主场 " : "客场 ") + score + " " + opponent + " · 第 " + fixture.Round + " 轮");
                string outcome = gf > ga ? "W" : gf == ga ? "D" : "L";
                ClubEngine.ProcessUserMatch(world, save, fixture, result, "联赛",
                    "第 " + fixture.Round + " 轮", outcome);
                save.ScoutMissionRound = -1;
                save.ScoutAdopted = false;
            }

            // AI 新闻室：每一场联赛（包括 AI 对 AI）都会产生战报和看台评论。
            Newsroom.BuildMatchFeed(world, save, fixture, result, "");
        }

        public static int SeedFor(SaveGame save, int round, string homeId, string awayId)
        {
            int hash = 17;
            hash = hash * 31 + save.Season;
            hash = hash * 31 + round;
            hash = hash * 31 + homeId.GetHashCode();
            hash = hash * 31 + awayId.GetHashCode();
            return hash & 0x7FFFFFFF;
        }

        public static Tactics AiTactics(Team team, int seed)
        {
            Rng rng = new Rng(seed);
            Tactics t = new Tactics();
            string[] formations = { "4-3-3", "4-4-2", "4-2-3-1", "3-5-2" };
            t.Formation = formations[rng.Next(formations.Length)];
            t.Pressing = 40 + rng.Next(35);
            t.LineHeight = 38 + rng.Next(32);
            t.Tempo = 42 + rng.Next(30);
            t.Width = 40 + rng.Next(35);
            t.Passing = rng.Next(3) == 0 ? "long" : rng.Next(2) == 0 ? "short" : "mixed";
            t.SetPiece = rng.Next(3) == 0 ? "far" : rng.Next(2) == 0 ? "short" : "near";
            if (team.Strength >= 84)
            {
                t.Pressing += 8;
                t.Tempo += 4;
            }
            else if (team.Strength <= 70)
            {
                t.Pressing -= 8;
                t.LineHeight -= 6;
            }
            return t;
        }

        public static string WeatherFor(int round, string homeId)
        {
            int hash = round * 17 + homeId.GetHashCode();
            int pick = (hash & 0x7FFFFFFF) % 10;
            if (pick < 6) return "晴";
            if (pick < 8) return "小雨";
            if (pick == 8) return "大风";
            return "高温";
        }

        public static string RefereeFor(int round, string homeId)
        {
            int pick = ((round * 13 + homeId.GetHashCode()) & 0x7FFFFFFF) % 10;
            if (pick < 6) return "正常";
            if (pick < 8) return "严格";
            return "宽松";
        }

        public static int UserPosition(World world, SaveGame save)
        {
            List<TableRow> table = Engine.BuildTable(world, save);
            for (int i = 0; i < table.Count; i++)
                if (table[i].TeamId == save.TeamId) return i + 1;
            return table.Count;
        }

        public static string SeasonGrade(World world, SaveGame save)
        {
            int position = UserPosition(world, save);
            int target = save.ObjectiveRank;
            if (position <= Math.Max(1, target - 2)) return "超预期";
            if (position <= target) return "达标";
            if (position <= target + 4) return "勉强及格";
            return "未达标";
        }

        public static bool StartNextSeason(World world, SaveGame save)
        {
            if (save == null || save.Sacked) return false;
            if (!SeasonFullyComplete(save)) return false;
            int lastPosition = UserPosition(world, save);
            ClubEngine.ProcessSeasonEnd(world, save);
            ApplyPromotionRelegation(world, save);
            if (ClubEngine.CheckBoardDismissal(world, save, "赛季目标或董事会承诺未达成", save.CurrentDate))
                return false;
            save.Season++;
            DateTime nextStart = DateTime.Parse(save.RoundDates.Count > 0 ? save.RoundDates[0] : "2026-08-15").AddYears(1);
            nextStart = nextStart.AddDays(-(((int)nextStart.DayOfWeek + 1) % 7));
            save.StartDate = nextStart.ToString("yyyy-MM-dd");
            save.CurrentDate = save.StartDate;
            save.Budget += 30 + Math.Max(0, 12 - lastPosition) * 3;
            save.FirstSeason = false;
            BuildSeason(world, save);
            ClubEngine.OnNewSeason(world, save);
            EuropeEngine.Build(world, save);
            CupEngine.Build(world, save);
            SeasonCalendar.ApplySeason(save);
            LeagueLife.EnsureSeason(world, save);
            DailyEvents.Reset(world, save);
            save.News.Insert(0, "新赛季启程：董事会继续信任你。");
            return true;
        }

        public static void ApplyPromotionRelegation(World world, SaveGame save)
        {
            bool inSecond = save.LeagueId.EndsWith("2");
            string topId = inSecond ? save.LeagueId.Substring(0, save.LeagueId.Length - 1) : save.LeagueId;
            string secondId = topId + "2";
            if (!world.LeagueById.ContainsKey(secondId) || !world.LeagueById.ContainsKey(topId)) return;

            List<TableRow> table = Engine.BuildTable(world, save);
            int position = table.FindIndex(r => r.TeamId == save.TeamId) + 1;
            if (position <= 0) return;

            if (!inSecond && position >= table.Count - 2)
            {
                List<Team> relegated = table.Skip(table.Count - 3).Select(r => world.Team(r.TeamId)).Where(t => t != null).ToList();
                List<Team> promoted = world.TeamsByLeague[secondId].OrderByDescending(t => t.Strength).Take(3).ToList();
                MoveTeams(world, save, relegated, secondId);
                MoveTeams(world, save, promoted, topId);
                save.LeagueId = secondId;
                save.Confidence = Math.Max(0, save.Confidence - 15);
                save.News.Insert(0, "降级：球队跌入" + world.LeagueById[secondId].Short + "，董事会要求下赛季立即升级。");
            }
            else if (inSecond && position <= 3)
            {
                List<Team> promoted = table.Take(3).Select(r => world.Team(r.TeamId)).Where(t => t != null).ToList();
                List<Team> relegated = world.TeamsByLeague[topId].OrderBy(t => t.Strength).Take(3).ToList();
                MoveTeams(world, save, promoted, topId);
                MoveTeams(world, save, relegated, secondId);
                save.LeagueId = topId;
                save.Confidence = Math.Min(100, save.Confidence + 10);
                save.News.Insert(0, "升级：球队回到" + world.LeagueById[topId].Short + "，董事会目标重新调整为保级。");
            }
        }

        private static void MoveTeams(World world, SaveGame save, List<Team> teams, string leagueId)
        {
            foreach (Team team in teams)
            {
                if (team == null || team.LeagueId == leagueId) continue;
                team.LeagueId = leagueId;
                save.TeamLeagueOverrides[team.Id] = leagueId;
            }
            world.Index();
        }
    }

    /* ------------------------------------------------------------------ */
    /* 比赛状态机                                                          */
    /* ------------------------------------------------------------------ */

    public class SimSide
    {
        public Team Team;
        public Tactics Tactics;
        public List<Player> XI = new List<Player>();
        public List<Player> Bench = new List<Player>();
        public TeamRating Rating;
        public int Goals;
        public int Shots;
        public int OnTarget;
        public double Xg;
        public int Corners;
        public int Cards;
        public int Saves;
        public int SubsUsed;
        public List<string> SubbedOff = new List<string>();
        /// <summary>开场首发；比赛中被换下或罚下也不影响这份名单。</summary>
        public List<string> Started = new List<string>();
        /// <summary>本场实际出场：首发 + 所有替补登场者。</summary>
        public List<string> Appeared = new List<string>();
        public Dictionary<string, double> Boosts = new Dictionary<string, double>();
        public bool IsHome;
    }

    public class MatchState
    {
        private const double BaseChance = 0.262;
        private const double BaseLeagueGoals = 1.25;

        private static readonly Dictionary<string, double> BaseXg = new Dictionary<string, double>
        {
            { "counter", 0.22 }, { "through", 0.17 }, { "cross", 0.11 },
            { "longshot", 0.05 }, { "setpiece", 0.12 }, { "penalty", 0.76 }
        };

        public SimSide Home;
        public SimSide Away;
        public int Minute;
        public int LastMinute;
        public bool Finished;
        public bool HalftimeDone;
        public List<MatchEvent> Events = new List<MatchEvent>();
        public Rng Rand;
        public string ControlledTeamId;
        public int DecisionsLeft;
        public PendingDecision Pending;
        public bool Detailed;
        public double HomeShare;
        public string Weather = "晴";
        public string Referee = "正常";
        public int HomeSupport = 60;
        public int ControlledMorale = 60;
        public double ControlledBoost = 1.0;
        /// <summary>本次比赛可能出现的指挥类型（1-2 种，按种子抽取，不同比赛不一样）。</summary>
        public List<string> DecisionDeck = new List<string>();
        /// <summary>体能数据（按球员 ID），用于体能相关的指挥。</summary>
        public Dictionary<string, int> Fitness = new Dictionary<string, int>();
        private int lastDecisionMinute = -99;
        private int decisionsFired = 0;
        /// <summary>进球后的短暂缓冲：重新开球、站位还没归位，接下来几分钟机会会明显变少。</summary>
        private int goalCooldownUntil = -1;
        public List<string> DecisionLog = new List<string>();
        private int timedDecisionMinute = -1;
        private string timedDecisionType = "";

        public MatchState(Team home, Team away, Tactics homeTactics, Tactics awayTactics,
            List<string> homeLineup, List<string> awayLineup, int seed, bool detailed, string controlledTeamId, int homeSupport = 60)
        {
            Rand = new Rng(seed);
            Detailed = detailed;
            ControlledTeamId = controlledTeamId;
            HomeSupport = homeSupport;
            LastMinute = 90 + Rand.Next(5);
            Home = MakeSide(home, homeTactics, homeLineup, true);
            Away = MakeSide(away, awayTactics, awayLineup, false);
            HomeShare = ControlShare();
            BuildDecisionDeck();
            if (detailed) AddEvent(1, "kickoff", null, null, 0, home.Name + " 对阵 " + away.Name + "，比赛开始！");
        }

        /// <summary>
        /// 一场比赛只暂停 1-2 次，而且不是每场都同一套剧本：
        /// 从「射门选择 / VAR 判罚 / 体能告急 / 场上冲突」里抽 1-2 种，其余随机发生在不同分钟。
        /// </summary>
        private void BuildDecisionDeck()
        {
            DecisionDeck.Clear();
            DecisionsLeft = 0;
            if (ControlledTeamId == null) return;

            int count = Rand.Next(100) < 55 ? 1 : 2;
            List<string> pool = new List<string> { "shot", "var", "tired", "card" };
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = Rand.Next(i + 1);
                string temp = pool[i]; pool[i] = pool[j]; pool[j] = temp;
            }
            for (int i = 0; i < count && i < pool.Count; i++) DecisionDeck.Add(pool[i]);
            DecisionsLeft = DecisionDeck.Count;
            DecisionLog.Add("deck=" + string.Join("/", DecisionDeck.ToArray()));

            timedDecisionType = "";
            timedDecisionMinute = -1;
            foreach (string type in DecisionDeck)
            {
                if (type == "tired") { timedDecisionType = "tired"; timedDecisionMinute = 58 + Rand.Next(14); break; }
                if (type == "card") { timedDecisionType = "card"; timedDecisionMinute = 26 + Rand.Next(44); break; }
            }
        }

        private bool CanUseDecision(string type)
        {
            return DecisionsLeft > 0 && DecisionDeck.Contains(type) && Minute - lastDecisionMinute >= 8;
        }

        /// <summary>用掉一种指挥，保证同一场比赛不会重复同一种剧本。</summary>
        private void ConsumeDecision(string type)
        {
            DecisionDeck.Remove(type);
            DecisionsLeft = Math.Max(0, DecisionsLeft - 1);
            lastDecisionMinute = Minute;
            decisionsFired++;
            DecisionLog.Add("fire:" + type + "@" + Minute);
        }

        private int FitnessOf(string playerId)
        {
            int fitness;
            return Fitness != null && Fitness.TryGetValue(playerId, out fitness) ? fitness : 100;
        }

        private SimSide ControlledSide()
        {
            if (ControlledTeamId == null) return null;
            return Home.Team.Id == ControlledTeamId ? Home : Away;
        }

        /// <summary>时间触发的指挥（体能告急 / 场上冲突）：到点触发一次。</summary>
        private bool TryTimedDecision(int minute)
        {
            if (Pending != null || DecisionsLeft <= 0) return false;
            if (timedDecisionMinute < 0 || minute < timedDecisionMinute) return false;
            string type = timedDecisionType;
            timedDecisionMinute = -1;
            SimSide side = ControlledSide();
            if (side == null) return false;
            bool fired = type == "tired" ? TryTiredDecision(side, minute) : TryCardDecision(side, minute);
            if (fired) ConsumeDecision(type);
            return fired;
        }

        /// <summary>兜底：到 75 分钟还没暂停过，就至少给一次指挥，避免整场空白。</summary>
        private bool TryFallbackDecision(int minute)
        {
            if (Pending != null || DecisionsLeft <= 0 || decisionsFired > 0) return false;
            SimSide side = ControlledSide();
            if (side == null) return false;
            List<string> choices = new List<string>();
            if (DecisionDeck.Contains("tired")) choices.Add("tired");
            choices.Add("card");
            choices.Add("setpiece");
            string pick = choices[Rand.Next(choices.Count)];
            if (pick == "tired" && TryTiredDecision(side, minute))
            {
                ConsumeDecision("tired");
                return true;
            }
            if (pick == "setpiece" && TrySetPieceDecision(side, minute))
            {
                ConsumeDecision(DecisionDeck.Count > 0 ? DecisionDeck[0] : "shot");
                return true;
            }
            if (!TryCardDecision(side, minute)) return false;
            ConsumeDecision(DecisionDeck.Contains("card") ? "card" : DecisionDeck[0]);
            return true;
        }

        /// <summary>前场定位球：给一次直接选择。</summary>
        private bool TrySetPieceDecision(SimSide side, int minute)
        {
            Player taker = side.XI.Where(p => p.Position != "GK")
                .OrderByDescending(p => p.Attributes.Finishing * 0.6 + p.Attributes.Technique * 0.4).FirstOrDefault();
            if (taker == null) return false;
            PendingDecision decision = new PendingDecision();
            decision.Type = "shot";
            decision.Minute = minute;
            decision.AttackerIndex = side.IsHome ? 0 : 1;
            decision.Kind = "setpiece";
            decision.Xg = 0.13;
            decision.Side = "attack";
            decision.ShooterId = taker.Id;
            decision.ShooterName = taker.Name;
            decision.KeeperId = keeperOf((side.IsHome ? Away : Home).XI).Id;
            decision.AttackerName = side.Team.Name;
            decision.Title = "前场定位球";
            decision.Subtitle = "第 " + minute + " 分钟 · " + taker.Name + " 站在球前，禁区里全是人";
            decision.Options.Add(new DecisionOption("overlap", "前点冲击", "抢前点，质量 +20%，10% 被解围"));
            decision.Options.Add(new DecisionOption("oneTwo", "战术配合", "短传后传中，质量 +25%，12% 被识破"));
            decision.Options.Add(new DecisionOption("slash", "直接攻门", "打近角，质量 +18%，18% 打在人墙上"));
            decision.Options.Add(new DecisionOption("slow", "稳稳传中", "把球送进禁区，质量 -10%"));
            Pending = decision;
            return true;
        }

        private bool TryTiredDecision(SimSide side, int minute)
        {
            Player tired = side.XI.Where(p => p.Position != "GK").OrderBy(p => FitnessOf(p.Id)).FirstOrDefault();
            if (tired == null) return false;
            int fitness = FitnessOf(tired.Id);
            if (fitness > 62) return false;
            Player fresh = side.Bench
                .Where(p => !side.XI.Any(x => x.Id == p.Id) && !side.SubbedOff.Contains(p.Id))
                .OrderByDescending(p => FitnessOf(p.Id)).ThenByDescending(p => p.Overall).FirstOrDefault();
            if (fresh == null || FitnessOf(fresh.Id) < fitness + 5) return false;

            PendingDecision decision = new PendingDecision();
            decision.Type = "tired";
            decision.Minute = minute;
            decision.Side = "tired";
            decision.OutId = tired.Id;
            decision.OutName = tired.Name;
            decision.InId = fresh.Id;
            decision.InName = fresh.Name;
            decision.Title = "体能告急";
            decision.Subtitle = "第 " + minute + " 分钟 · " + tired.Name + " 体能只剩 " + fitness + "，还在硬撑";
            decision.Options.Add(new DecisionOption("sub", "换下他", "让 " + fresh.Name + " 上场（体能 " + FitnessOf(fresh.Id) + "）"));
            decision.Options.Add(new DecisionOption("keep", "让他坚持", "保留进攻火力，但状态下滑、可能受伤"));
            Pending = decision;
            return true;
        }

        private bool TryCardDecision(SimSide side, int minute)
        {
            Player target = side.XI.Where(p => p.Position != "GK").OrderByDescending(p => p.Overall).FirstOrDefault();
            if (target == null) return false;
            PendingDecision decision = new PendingDecision();
            decision.Type = "card";
            decision.Minute = minute;
            decision.Side = "card";
            decision.OutId = target.Id;
            decision.OutName = target.Name;
            decision.Title = "场上冲突";
            decision.Subtitle = "第 " + minute + " 分钟 · 对手放倒 " + target.Name + "，双方球员顶在一起";
            decision.Options.Add(new DecisionOption("calm", "拉开球员", "避免吃牌，情绪平稳"));
            decision.Options.Add(new DecisionOption("hard", "强硬回应", "全队气势 +4%，25% 吃黄牌"));
            Pending = decision;
            return true;
        }

        private SimSide MakeSide(Team team, Tactics tactics, List<string> lineup, bool home)
        {
            SimSide side = new SimSide();
            side.Team = team;
            side.Tactics = tactics;
            side.IsHome = home;
            side.XI = Engine.ResolveXI(team, lineup, tactics);
            side.Bench = team.Players.Where(p => !side.XI.Any(x => x.Id == p.Id)).OrderByDescending(p => p.Overall).ToList();
            side.Started = side.XI.Select(p => p.Id).ToList();
            side.Appeared = side.XI.Select(p => p.Id).ToList();
            side.Rating = Engine.RateXI(side.XI, tactics);
            return side;
        }

        private double ControlShare()
        {
            double home = Home.Rating.Control * 1.03;
            double away = Away.Rating.Control;
            return home / Math.Max(0.01, home + away);
        }

        public void PlayMinutes(int toMinute)
        {
            int limit = Math.Min(toMinute, LastMinute);
            for (int minute = Minute + 1; minute <= limit; minute++)
            {
                Minute = minute;
                SimulateMinute(minute);
                if (Pending != null) return;
            }
            if (!HalftimeDone && Minute >= 45)
            {
                AddEvent(45, "halftime", null, null, 0,
                    "半场结束，" + Home.Team.Name + " " + Home.Goals + "-" + Away.Goals + " " + Away.Team.Name + "。");
                HalftimeDone = true;
            }
        }

        private void SimulateMinute(int minute)
        {
            if (TryTimedDecision(minute)) return;
            if (minute >= 75 && TryFallbackDecision(minute)) return;

            double cardRate = 0.016 * (Referee == "严格" ? 1.6 : Referee == "宽松" ? 0.6 : 1);
            if (Rand.Chance(cardRate))
            {
                SimSide side = Rand.NextDouble() < HomeShare ? Home : Away;
                List<Player> outfield = side.XI.Where(p => p.Position != "GK").ToList();
                if (outfield.Count > 0)
                {
                    Player offender = outfield[Rand.Next(outfield.Count)];
                    side.Cards++;
                    AddEvent(minute, "card", side.Team.Id, offender.Id, 0, offender.Name + " 铲球动作过大，吃到一张黄牌。");
                }
            }

            if (Rand.Chance(0.0012))
            {
                SimSide side = Rand.NextDouble() < HomeShare ? Home : Away;
                if (side.XI.Count > 0)
                {
                    Player player = side.XI[Rand.Next(side.XI.Count)];
                    side.Boosts["xg"] = Boost(side, "xg", 0.97);
                    side.Boosts["defenseXg"] = Boost(side, "defenseXg", 1.02);
                    AddEvent(minute, "injury", side.Team.Id, player.Id, 0, player.Name + " 受伤倒地，咬牙坚持比赛。");
                }
            }

            if (Rand.Chance(0.0006))
            {
                SimSide side = Rand.NextDouble() < HomeShare ? Home : Away;
                List<Player> candidates = side.XI.Where(p => p.Position != "GK").ToList();
                if (candidates.Count > 0 && side.XI.Count > 8)
                {
                    Player player = candidates[Rand.Next(candidates.Count)];
                    side.XI.RemoveAll(p => p.Id == player.Id);
                    side.Cards++;
                    side.Rating = Engine.RateXI(side.XI, side.Tactics);
                    HomeShare = ControlShare();
                    AddEvent(minute, "red", side.Team.Id, player.Id, 0, "红牌！" + player.Name + " 被直接罚下，球队少打一人。");
                }
            }

            int attackingIndex = Rand.NextDouble() < HomeShare ? 0 : 1;
            SimSide attacker = attackingIndex == 0 ? Home : Away;
            SimSide defender = attackingIndex == 0 ? Away : Home;

            double ratio = (attacker.Rating.Attack + 8) / (defender.Rating.Defense + 8);
            double opponentPress = (defender.Tactics.Pressing - 50) / 50.0;
            double support = attacker.IsHome ? 1 + 0.05 * ((HomeSupport - 60) / 60.0) : 1;
            double chance = BaseChance * Math.Pow(ratio, 0.9) * (attacker.IsHome ? 1.11 : 0.93)
                * support * Engine.Mods(attacker.Tactics).Chance * Boost(attacker, "chance", 1)
                * (1 + 0.08 * opponentPress);
            if (ControlledTeamId != null && attacker.Team.Id == ControlledTeamId)
            {
                chance *= 0.97 + ControlledMorale / 100.0 * 0.06;
                chance *= ControlledBoost;
            }
            chance = Clamp(chance, 0.08, 0.55);
            if (Minute <= goalCooldownUntil) chance *= 0.5;
            if (!Rand.Chance(chance)) return;

            double opponentLine = (defender.Tactics.LineHeight - 50) / 50.0;
            List<KeyValuePair<string, double>> kinds = new List<KeyValuePair<string, double>>();
            kinds.Add(new KeyValuePair<string, double>("longshot", 34));
            kinds.Add(new KeyValuePair<string, double>("cross", 26 * Engine.Mods(attacker.Tactics).Cross * Boost(attacker, "crossWeight", 1)));
            kinds.Add(new KeyValuePair<string, double>("through", 25));
            kinds.Add(new KeyValuePair<string, double>("counter", 15 * Engine.Mods(attacker.Tactics).Counter * (1 + 0.3 * opponentLine)));
            kinds.Add(new KeyValuePair<string, double>("setpiece", attacker.Tactics.SetPiece == "far" ? 11 : attacker.Tactics.SetPiece == "near" ? 10 : 7));
            kinds.Add(new KeyValuePair<string, double>("penalty", 0.9 * (Referee == "严格" ? 1.8 : Referee == "宽松" ? 0.5 : 1)));
            string kind = WeightedPick(kinds);

            Player shooter = PickShooter(attacker.XI);
            Player assist = Rand.Chance(0.72) ? PickAssist(attacker.XI, shooter.Id) : null;
            Player keeper = keeperOf(defender.XI);

            double xg = BaseXg[kind];
            xg *= Math.Pow(ratio, 0.7);
            xg *= Engine.Mods(attacker.Tactics).Xg;
            if (kind == "counter") xg *= 1 + 0.2 * opponentLine;
            if (kind == "through") xg *= Boost(attacker, "throughXg", 1);
            else if (kind == "longshot") xg *= Boost(attacker, "longshotXg", 1);
            else if (kind == "counter") xg *= Boost(attacker, "counterXg", 1);
            else if (kind == "setpiece")
                xg *= attacker.Tactics.SetPiece == "far" ? 1.12 : attacker.Tactics.SetPiece == "near" ? 1.08 : 0.92;

            xg *= Boost(attacker, "xg", 1);
            xg *= Boost(defender, "defenseXg", 1);
            xg *= Math.Pow(shooter.Attributes.Finishing / 75.0, 0.45);
            xg *= Math.Pow(75.0 / Math.Max(1, keeper.Attributes.Positioning), 0.3);
            xg *= attacker.IsHome ? 1.05 : 0.97;

            if (Weather == "小雨") xg *= kind == "cross" ? 0.84 : 0.94;
            else if (Weather == "大风") xg *= kind == "longshot" ? 0.88 : 0.96;
            else if (Weather == "高温") xg *= 0.97;

            xg *= 0.9 + Rand.NextDouble() * 0.2;
            if (ControlledTeamId != null && attacker.Team.Id == ControlledTeamId)
                xg *= (0.97 + ControlledMorale / 100.0 * 0.06) * ControlledBoost;
            if (kind == "penalty")
                xg = 0.76 * (attacker.IsHome ? 1.02 : 0.98) * (0.95 + Rand.NextDouble() * 0.1);
            xg = Clamp(xg, 0.02, 0.85);

            if (ControlledTeamId != null && Detailed && xg >= 0.13
                && minute > 20 && minute < LastMinute - 3
                && (attacker.Team.Id == ControlledTeamId || defender.Team.Id == ControlledTeamId)
                && CanUseDecision("shot") && Rand.Chance(0.45))
            {
                bool attacking = attacker.Team.Id == ControlledTeamId;
                PendingDecision decision = new PendingDecision();
                decision.Type = "shot";
                decision.Minute = minute;
                decision.AttackerIndex = attackingIndex;
                decision.Kind = kind;
                decision.Xg = xg;
                decision.Side = attacking ? "attack" : "defend";
                decision.ShooterId = shooter.Id;
                decision.ShooterName = shooter.Name;
                decision.KeeperId = keeper.Id;
                decision.AttackerName = attacker.Team.Name;
                decision.Title = attacking ? "关键进攻" : "防守危机";
                decision.Subtitle = attacking
                    ? "第 " + minute + " 分钟 · 你的球队在禁区前沿拿到机会"
                    : "第 " + minute + " 分钟 · 对手打穿了你的防线";
                if (attacking)
                {
                    decision.Options.Add(new DecisionOption("overlap", "边后卫套上", "传中质量 +20%，10% 被提前封堵"));
                    decision.Options.Add(new DecisionOption("oneTwo", "中路二过一", "直塞质量 +25%，12% 被识破"));
                    decision.Options.Add(new DecisionOption("slash", "个人突破", "射门质量 +18%，18% 被断球"));
                    decision.Options.Add(new DecisionOption("slow", "控制节奏", "稳住球权，射门质量 -10%"));
                }
                else
                {
                    decision.Options.Add(new DecisionOption("hold", "回收落位", "射门质量 -30%，把球权让出去"));
                    decision.Options.Add(new DecisionOption("press", "上抢逼抢", "40% 直接断球，失败质量 -10%"));
                    decision.Options.Add(new DecisionOption("offside", "造越位", "45% 断球，失败送单刀 +70%"));
                    decision.Options.Add(new DecisionOption("keeper", "门将出击", "55% 把质量压到 -40%，失败可能被吊射"));
                }
                ConsumeDecision("shot");
                Pending = decision;
                return;
            }

            ResolveShot(minute, attackingIndex, kind, shooter, assist, keeper, xg);
        }

        /// <summary>带球突破：赌一次一对一。</summary>
        private void ApplySlash(PendingDecision pending)
        {
            SimSide attacker = pending.AttackerIndex == 0 ? Home : Away;
            SimSide defender = pending.AttackerIndex == 0 ? Away : Home;
            Player shooter = attacker.XI.FirstOrDefault(p => p.Id == pending.ShooterId) ?? attacker.XI[0];
            if (Rand.Chance(0.18))
            {
                AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "带球突破被断，进攻就此结束。");
                return;
            }
            ResolveShot(pending.Minute, pending.AttackerIndex, pending.Kind, shooter, null,
                keeperOf(defender.XI), Clamp(pending.Xg * 1.18, 0.02, 0.9));
        }


        private static double Boost(SimSide side, string key, double fallback)
        {
            double value;
            return side.Boosts.TryGetValue(key, out value) ? value : fallback;
        }

        private static void AddBoost(SimSide side, string key, double multiplier)
        {
            double value;
            side.Boosts.TryGetValue(key, out value);
            if (value == 0) value = 1;
            side.Boosts[key] = value * multiplier;
        }

        private string WeightedPick(List<KeyValuePair<string, double>> items)
        {
            double total = items.Sum(i => i.Value);
            double ticket = Rand.NextDouble() * total;
            foreach (KeyValuePair<string, double> entry in items)
            {
                ticket -= entry.Value;
                if (ticket <= 0) return entry.Key;
            }
            return items[items.Count - 1].Key;
        }

        private Player PickShooter(List<Player> xi)
        {
            List<Player> candidates = xi.Where(p => p.Position != "GK").ToList();
            if (candidates.Count == 0) return xi[0];
            double total = candidates.Sum(p => ScoringWeight(p));
            double ticket = Rand.NextDouble() * total;
            foreach (Player player in candidates)
            {
                ticket -= ScoringWeight(player);
                if (ticket <= 0) return player;
            }
            return candidates[candidates.Count - 1];
        }

        private Player PickAssist(List<Player> xi, string excludeId)
        {
            List<Player> candidates = xi.Where(p => p.Position != "GK" && p.Id != excludeId).ToList();
            if (candidates.Count == 0) return xi[0];
            double total = candidates.Sum(p => AssistWeight(p));
            double ticket = Rand.NextDouble() * total;
            foreach (Player player in candidates)
            {
                ticket -= AssistWeight(player);
                if (ticket <= 0) return player;
            }
            return candidates[candidates.Count - 1];
        }

        private static double ScoringWeight(Player player)
        {
            double bonus;
            switch (player.Position)
            {
                case "CB": bonus = 0.15; break;
                case "LB": bonus = 0.2; break;
                case "RB": bonus = 0.2; break;
                case "DM": bonus = 0.35; break;
                case "CM": bonus = 0.8; break;
                case "AM": bonus = 1.4; break;
                case "LW": bonus = 1.8; break;
                case "RW": bonus = 1.8; break;
                case "ST": bonus = 3.0; break;
                default: bonus = 0; break;
            }
            return (player.Attributes.Finishing + player.Attributes.Positioning * 0.5 + player.Attributes.Technique * 0.2) * bonus;
        }

        private static double AssistWeight(Player player)
        {
            double bonus;
            switch (player.Position)
            {
                case "CB": bonus = 0.25; break;
                case "LB": bonus = 0.6; break;
                case "RB": bonus = 0.6; break;
                case "DM": bonus = 0.7; break;
                case "CM": bonus = 1.5; break;
                case "AM": bonus = 1.6; break;
                case "LW": bonus = 1.3; break;
                case "RW": bonus = 1.3; break;
                case "ST": bonus = 0.8; break;
                default: bonus = 0; break;
            }
            return (player.Attributes.Passing * 0.6 + player.Attributes.Vision * 0.4) * bonus;
        }

        private static Player keeperOf(List<Player> xi)
        {
            Player keeper = xi.FirstOrDefault(p => p.Position == "GK");
            return keeper != null ? keeper : xi[xi.Count - 1];
        }

        private void CompleteGoal(int minute, int attackerIndex, string kind, Player shooter, Player assist, Player keeper, double xg, bool varChecked = false)
        {
            SimSide attacker = attackerIndex == 0 ? Home : Away;
            SimSide defender = attackerIndex == 0 ? Away : Home;
            if (!varChecked && Rand.Chance(0.035))
            {
                attacker.OnTarget++;
                AddEvent(minute, "var", attacker.Team.Id, shooter.Id, xg,
                    "VAR 介入：" + shooter.Name + " 的进球因越位被判无效，比分不变！");
                return;
            }
            attacker.Goals++;
            attacker.OnTarget++;
            goalCooldownUntil = minute + 4;
            Scene scene = Detailed ? BuildScene(kind, attacker.Team.Id, defender.Team.Id) : null;
            AddEvent(minute, "goal", attacker.Team.Id, shooter.Id, xg,
                GoalText(kind, shooter, assist, keeper), scene, assist != null ? assist.Id : null);
        }

        private void ResolveShot(int minute, int attackerIndex, string kind, Player shooter, Player assist, Player keeper, double xg)
        {
            SimSide attacker = attackerIndex == 0 ? Home : Away;
            SimSide defender = attackerIndex == 0 ? Away : Home;
            attacker.Shots++;
            attacker.Xg += xg;

            bool goal = Rand.Chance(xg);
            if (goal && ControlledTeamId != null && Detailed && attacker.Team.Id != ControlledTeamId
                && minute < LastMinute - 3 && CanUseDecision("var"))
            {
                // 对手进球：先停下来让主教练决定要不要向裁判施压，再结算这个球。
                PendingDecision varDecision = new PendingDecision();
                varDecision.Type = "var";
                varDecision.Minute = minute;
                varDecision.AttackerIndex = attackerIndex;
                varDecision.Kind = kind;
                varDecision.Xg = xg;
                varDecision.Side = "var";
                varDecision.ShooterId = shooter.Id;
                varDecision.ShooterName = shooter.Name;
                varDecision.KeeperId = keeper.Id;
                varDecision.AttackerName = attacker.Team.Name;
                varDecision.GoalPending = true;
                varDecision.GoalAssistId = assist != null ? assist.Id : null;
                varDecision.Title = "这个进球算吗？";
                varDecision.Subtitle = "第 " + minute + " 分钟 · " + shooter.Name + " 的进球正在被检查";
                varDecision.Options.Add(new DecisionOption("accept", "接受判罚", "不再纠缠，把注意力放回比赛"));
                varDecision.Options.Add(new DecisionOption("protest", "向裁判施压", "35% 取消进球；失败可能吃黄牌"));
                ConsumeDecision("var");
                Pending = varDecision;
                return;
            }
            if (goal)
            {
                CompleteGoal(minute, attackerIndex, kind, shooter, assist, keeper, xg);
                return;
            }

            if (Rand.Chance(0.55))
            {
                attacker.OnTarget++;
                defender.Saves++;
                Scene scene = Detailed && xg >= 0.12 ? BuildScene(kind, attacker.Team.Id, defender.Team.Id) : null;
                AddEvent(minute, "save", attacker.Team.Id, shooter.Id, xg,
                    shooter.Name + " 的射门被 " + keeper.Name + " 飞身扑出！", scene);
                if (Rand.Chance(0.28))
                {
                    attacker.Corners++;
                    AddEvent(minute, "corner", attacker.Team.Id, null, 0, attacker.Team.Name + " 获得角球。");
                }
                return;
            }

            AddEvent(minute, "miss", attacker.Team.Id, shooter.Id, xg,
                shooter.Name + " 的射门高出横梁。");
            if (Rand.Chance(0.3))
            {
                attacker.Corners++;
                AddEvent(minute, "corner", attacker.Team.Id, null, 0, attacker.Team.Name + " 获得角球。");
            }
        }

        private string GoalText(string kind, Player scorer, Player assist, Player keeper)
        {
            string[] options;
            switch (kind)
            {
                case "counter":
                    options = new string[] {
                        scorer.Name + " 断球后一路推进，单刀面对 " + keeper.Name + " 冷静推射破门！",
                        "反击！" + scorer.Name + " 甩开回追的后卫，低射入网！",
                        scorer.Name + " 在快速反击中抢点得手，皮球应声入网！" };
                    break;
                case "through":
                    options = new string[] {
                        (assist != null ? assist.Name : "队友") + " 送出直塞打穿防线，" + scorer.Name + " 反越位成功，推射远角得手！",
                        (assist != null ? assist.Name : "队友") + " 的手术刀直传，" + scorer.Name + " 插上单刀破门！",
                        scorer.Name + " 接到直塞，冷静挑过 " + keeper.Name + "！" };
                    break;
                case "cross":
                    options = new string[] {
                        (assist != null ? assist.Name : "队友") + " 弧线传中，" + scorer.Name + " 高高跃起头球破门！",
                        (assist != null ? assist.Name : "队友") + " 下底传中，" + scorer.Name + " 前点一蹭，球进了！",
                        (assist != null ? assist.Name : "队友") + " 起球，" + scorer.Name + " 力压后卫头槌入网！" };
                    break;
                case "longshot":
                    options = new string[] {
                        scorer.Name + " 在禁区外突然起脚，皮球直挂死角！",
                        scorer.Name + " 远射！球打在门柱内侧弹进网窝！",
                        scorer.Name + " 扣过防守球员后一脚世界波，" + keeper.Name + " 毫无办法！" };
                    break;
                case "setpiece":
                    options = new string[] {
                        "角球开出，" + scorer.Name + " 在门前混战中捅射破门！",
                        "任意球开出，" + scorer.Name + " 抢点头球得手！",
                        "战术角球配合，" + scorer.Name + " 近距离推射入网！" };
                    break;
                default:
                    options = new string[] {
                        scorer.Name + " 站在点球点前，骗过 " + keeper.Name + "，稳稳罚进！",
                        scorer.Name + " 主罚点球，大力抽射中路得手！",
                        "点球！" + scorer.Name + " 冷静推射死角，球进了！" };
                    break;
            }
            return options[Rand.Next(options.Length)] + " " + Home.Team.Name + " " + Home.Goals + "-" + Away.Goals + " " + Away.Team.Name;
        }

        public void ResolvePending(string choice)
        {
            PendingDecision pending = Pending;
            Pending = null;
            if (pending == null) return;
            DecisionLog.Add("resolve:" + pending.Type);

            if (pending.Type == "var") { ResolveVar(pending, choice); return; }
            if (pending.Type == "tired") { ResolveTired(pending, choice); return; }
            if (pending.Type == "card") { ResolveCard(pending, choice); return; }
            if (pending.Type == "shot" && choice == "slash") { ApplySlash(pending); return; }

            SimSide attacker = pending.AttackerIndex == 0 ? Home : Away;
            SimSide defender = pending.AttackerIndex == 0 ? Away : Home;
            Player shooter = attacker.XI.FirstOrDefault(p => p.Id == pending.ShooterId) ?? attacker.XI[0];
            Player keeper = defender.XI.FirstOrDefault(p => p.Id == pending.KeeperId) ?? keeperOf(defender.XI);
            double xg = pending.Xg;

            if (pending.Side == "defend")
            {
                if (choice == "hold") xg *= 0.7;
                else if (choice == "press")
                {
                    if (Rand.Chance(0.4))
                    {
                        AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "上抢成功！防守球员把球断了下来。");
                        return;
                    }
                    xg *= 0.9;
                }
                else if (choice == "offside")
                {
                    if (Rand.Chance(0.45))
                    {
                        AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "越位！边裁举旗，进攻被吹停。");
                        return;
                    }
                    xg *= 1.7;
                }
                else if (choice == "keeper")
                {
                    if (Rand.Chance(0.55)) xg *= 0.6;
                    else if (Rand.Chance(0.5)) xg *= 1.9;
                }
            }
            else
            {
                if (choice == "overlap")
                {
                    if (Rand.Chance(0.1))
                    {
                        AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "边后卫套上后传中被封堵。");
                        return;
                    }
                    xg *= 1.2;
                }
                else if (choice == "oneTwo")
                {
                    if (Rand.Chance(0.12))
                    {
                        AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "二过一被识破，进攻中断。");
                        return;
                    }
                    xg *= 1.25;
                }
                else if (choice == "slow") xg *= 0.9;
                else if (choice == "power")
                {
                    if (Rand.Chance(0.15))
                    {
                        AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "强行攻门，球打高了。");
                        return;
                    }
                    xg *= 1.35;
                }
                else if (choice == "placed") xg *= 1.15;
                else if (choice == "volley")
                {
                    if (Rand.Chance(0.3))
                    {
                        AddEvent(pending.Minute, "miss", attacker.Team.Id, null, 0, "凌空抽射，球打偏了。");
                        return;
                    }
                    xg *= 1.55;
                }
            }

            ResolveShot(pending.Minute, pending.AttackerIndex, pending.Kind, shooter, null, keeper, Clamp(xg, 0.02, 0.9));
        }

        private void ResolveVar(PendingDecision pending, string choice)
        {
            SimSide attacker = pending.AttackerIndex == 0 ? Home : Away;
            SimSide defender = pending.AttackerIndex == 0 ? Away : Home;
            Player shooter = attacker.XI.FirstOrDefault(p => p.Id == pending.ShooterId) ?? attacker.XI[0];
            Player keeper = defender.XI.FirstOrDefault(p => p.Id == pending.KeeperId) ?? keeperOf(defender.XI);
            Player assist = string.IsNullOrEmpty(pending.GoalAssistId)
                ? null : attacker.XI.FirstOrDefault(p => p.Id == pending.GoalAssistId);

            if (choice == "protest")
            {
                if (Rand.Chance(0.35))
                {
                    AddEvent(pending.Minute, "var", attacker.Team.Id, pending.ShooterId, pending.Xg,
                        "主教练冲到技术区抗议，VAR 回看后判罚进球无效！" + pending.ShooterName + " 的进球被取消。");
                    return;
                }
                SimSide controlled = ControlledSide();
                if (controlled != null && Rand.Chance(0.25))
                {
                    controlled.Cards++;
                    AddEvent(pending.Minute, "card", controlled.Team.Id, null, 0, "抗议过激，场边吃到了黄牌。");
                }
            }
            CompleteGoal(pending.Minute, pending.AttackerIndex, pending.Kind, shooter, assist, keeper, pending.Xg, true);
        }

        private void ResolveTired(PendingDecision pending, string choice)
        {
            SimSide side = ControlledSide();
            if (side == null) return;
            if (choice == "sub")
            {
                if (ApplySubstitution(ControlledTeamId, pending.OutId, pending.InId)) return;
                AddEvent(pending.Minute, "tactics", ControlledTeamId, pending.OutId, 0, "换人没有完成，只能让他继续坚持。");
                choice = "keep";
            }
            AddBoost(side, "xg", 0.94);
            AddBoost(side, "defenseXg", 1.04);
            AddEvent(pending.Minute, "tactics", ControlledTeamId, pending.OutId, 0,
                pending.OutName + " 咬牙留在场上，冲刺和回追都明显慢了一拍。");
            if (Rand.Chance(0.12))
                AddEvent(pending.Minute, "injury", ControlledTeamId, pending.OutId, 0,
                    pending.OutName + " 撑不住了，捂着大腿倒在边线上。");
        }

        private void ResolveCard(PendingDecision pending, string choice)
        {
            SimSide side = ControlledSide();
            if (side == null) return;
            if (choice != "hard")
            {
                AddEvent(pending.Minute, "tactics", ControlledTeamId, pending.OutId, 0,
                    "你把球员拉开，冲突没有继续升级。");
                return;
            }
            AddBoost(side, "chance", 1.04);
            if (Rand.Chance(0.25))
            {
                side.Cards++;
                AddEvent(pending.Minute, "card", ControlledTeamId, pending.OutId, 0,
                    "强硬回应换来一张黄牌，" + pending.OutName + " 需要收着踢了。");
                return;
            }
            AddEvent(pending.Minute, "tactics", ControlledTeamId, pending.OutId, 0,
                "球员强硬回应，看台上的气势起来了。");
        }

        /// <summary>没得选时的默认处理（自动模拟、跳过比赛时用）。</summary>
        public string DefaultChoice()
        {
            if (Pending == null || Pending.Options.Count == 0) return "";
            return Pending.Options[0].Key;
        }

        public void ChangeTactics(string teamId, Tactics tactics)
        {
            SimSide side = Home.Team.Id == teamId ? Home : Away;
            if (side.Team.Id != teamId) return;
            side.Tactics = tactics;
            side.Rating = Engine.RateXI(side.XI, tactics);
            HomeShare = ControlShare();
            AddEvent(Minute, "tactics", teamId, null, 0, "战术调整：切换为 " + tactics.Formation + "。");
        }

        public bool ApplySubstitution(string teamId, string outId, string inId)
        {
            SimSide side = Home.Team.Id == teamId ? Home : Away;
            if (side.Team.Id != teamId || side.SubsUsed >= 5) return false;
            int slot = side.XI.FindIndex(p => p.Id == outId);
            Player incoming = side.Team.Players.FirstOrDefault(p => p.Id == inId);
            if (slot < 0 || incoming == null) return false;
            if (side.XI.Any(p => p.Id == inId) || side.SubbedOff.Contains(inId)) return false;

            string outName = side.XI[slot].Name;
            side.XI[slot] = incoming;
            side.SubbedOff.Add(outId);
            if (!side.Appeared.Contains(inId)) side.Appeared.Add(inId);
            side.SubsUsed++;
            side.Rating = Engine.RateXI(side.XI, side.Tactics);
            HomeShare = ControlShare();
            AddEvent(Minute, "substitution", teamId, inId, 0, "换人：" + incoming.Name + " 替下 " + outName + "。");
            return true;
        }

        public void ApplyInstruction(string teamId, string instruction)
        {
            SimSide side = Home.Team.Id == teamId ? Home : Away;
            if (side.Team.Id != teamId) return;
            if (instruction == "attack-left")
            {
                AddBoost(side, "crossWeight", 1.12);
                AddBoost(side, "chance", 1.03);
            }
            else if (instruction == "close-core")
            {
                AddBoost(side, "defenseXg", 0.93);
            }
            else if (instruction == "high-press")
            {
                AddBoost(side, "chance", 1.05);
                AddBoost(side, "defenseXg", 1.02);
            }
            AddEvent(0, "tactics", teamId, null, 0,
                "针对性指令：" + (instruction == "attack-left" ? "强攻左路" : instruction == "close-core" ? "限制核心" : "高位逼抢"));
        }

        public void ApplyTalk(string teamId, string talk)
        {
            SimSide side = Home.Team.Id == teamId ? Home : Away;
            if (side.Team.Id != teamId) return;
            if (talk == "encourage")
            {
                AddBoost(side, "chance", 1.04);
                AddBoost(side, "xg", 1.03);
            }
            else if (talk == "hairdryer")
            {
                AddBoost(side, "chance", 1.06);
                AddBoost(side, "defenseXg", 1.04);
            }
            else
            {
                AddBoost(side, "defenseXg", 0.96);
            }
            AddEvent(45, "talk", teamId, null, 0, "半场训话：" + (talk == "encourage" ? "鼓励球员，继续压上。" : talk == "hairdryer" ? "严厉训斥，要求提速。" : "要求稳住阵脚，先别丢球。"));
        }

        public void AddEvent(int minute, string type, string teamId, string playerId, double xg, string text)
        {
            AddEvent(minute, type, teamId, playerId, xg, text, null);
        }

        public void AddEvent(int minute, string type, string teamId, string playerId, double xg, string text, Scene scene)
        {
            AddEvent(minute, type, teamId, playerId, xg, text, scene, null);
        }

        public void AddEvent(int minute, string type, string teamId, string playerId, double xg, string text, Scene scene, string assistId)
        {
            if (!Detailed && type != "goal" && type != "card" && type != "injury" && type != "red" && type != "substitution") return;
            MatchEvent ev = new MatchEvent();
            ev.Minute = minute;
            ev.Type = type;
            ev.TeamId = teamId;
            ev.PlayerId = playerId;
            ev.AssistId = assistId;
            ev.Xg = xg;
            ev.Text = text;
            ev.Scene = scene;
            Events.Add(ev);
        }

        public MatchStats Stats()
        {
            MatchStats stats = new MatchStats();
            stats.PossessionHome = (int)Math.Round(HomeShare * 100);
            stats.ShotsHome = Home.Shots; stats.ShotsAway = Away.Shots;
            stats.OnTargetHome = Home.OnTarget; stats.OnTargetAway = Away.OnTarget;
            stats.XgHome = Home.Xg; stats.XgAway = Away.Xg;
            stats.CornersHome = Home.Corners; stats.CornersAway = Away.Corners;
            stats.CardsHome = Home.Cards; stats.CardsAway = Away.Cards;
            return stats;
        }

        public MatchResultData FinishMatch()
        {
            if (!Finished)
            {
                Finished = true;
                AddEvent(LastMinute, "fulltime", null, null, 0,
                    "终场哨响，" + Home.Team.Name + " " + Home.Goals + "-" + Away.Goals + " " + Away.Team.Name + "。");
            }
            MatchResultData result = new MatchResultData();
            result.HomeId = Home.Team.Id;
            result.AwayId = Away.Team.Id;
            result.HomeGoals = Home.Goals;
            result.AwayGoals = Away.Goals;
            result.Events = Events.OrderBy(e => e.Minute).ToList();
            result.Stats = Stats();
            result.HomeLineup = Home.XI.Select(p => p.Id).ToList();
            result.AwayLineup = Away.XI.Select(p => p.Id).ToList();
            result.HomeStarted = new List<string>(Home.Started);
            result.AwayStarted = new List<string>(Away.Started);
            result.HomeAppeared = new List<string>(Home.Appeared);
            result.AwayAppeared = new List<string>(Away.Appeared);
            result.Weather = Weather;
            result.Referee = Referee;
            return result;
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        public Scene BuildScene(string kind, string attackerTeamId, string defenderTeamId)
        {
            List<PointF> path = new List<PointF>();
            List<PointF> attackers = new List<PointF>();
            List<PointF> defenders = new List<PointF>();

            switch (kind)
            {
                case "counter":
                    path.AddRange(new PointF[] { new PointF(0.32f, 0.56f), new PointF(0.54f, 0.46f), new PointF(0.76f, 0.42f), new PointF(0.90f, 0.48f) });
                    attackers.AddRange(new PointF[] { new PointF(0.36f, 0.58f), new PointF(0.56f, 0.44f), new PointF(0.74f, 0.38f), new PointF(0.86f, 0.60f), new PointF(0.68f, 0.62f) });
                    defenders.AddRange(new PointF[] { new PointF(0.62f, 0.52f), new PointF(0.72f, 0.46f), new PointF(0.82f, 0.38f), new PointF(0.86f, 0.58f) });
                    break;
                case "through":
                    path.AddRange(new PointF[] { new PointF(0.40f, 0.62f), new PointF(0.62f, 0.52f), new PointF(0.82f, 0.46f) });
                    attackers.AddRange(new PointF[] { new PointF(0.40f, 0.62f), new PointF(0.82f, 0.46f), new PointF(0.70f, 0.70f), new PointF(0.90f, 0.62f), new PointF(0.60f, 0.36f) });
                    defenders.AddRange(new PointF[] { new PointF(0.58f, 0.50f), new PointF(0.70f, 0.42f), new PointF(0.78f, 0.56f), new PointF(0.86f, 0.36f) });
                    break;
                case "cross":
                    path.AddRange(new PointF[] { new PointF(0.82f, 0.16f), new PointF(0.87f, 0.34f), new PointF(0.85f, 0.50f) });
                    attackers.AddRange(new PointF[] { new PointF(0.82f, 0.16f), new PointF(0.84f, 0.50f), new PointF(0.88f, 0.44f), new PointF(0.90f, 0.58f), new PointF(0.72f, 0.40f) });
                    defenders.AddRange(new PointF[] { new PointF(0.80f, 0.46f), new PointF(0.86f, 0.54f), new PointF(0.90f, 0.42f), new PointF(0.76f, 0.58f) });
                    break;
                case "longshot":
                    path.AddRange(new PointF[] { new PointF(0.48f, 0.50f), new PointF(0.68f, 0.56f), new PointF(0.76f, 0.50f) });
                    attackers.AddRange(new PointF[] { new PointF(0.76f, 0.50f), new PointF(0.90f, 0.42f), new PointF(0.88f, 0.60f), new PointF(0.62f, 0.40f), new PointF(0.58f, 0.66f) });
                    defenders.AddRange(new PointF[] { new PointF(0.70f, 0.46f), new PointF(0.78f, 0.58f), new PointF(0.84f, 0.40f), new PointF(0.86f, 0.62f) });
                    break;
                default:
                    path.AddRange(new PointF[] { new PointF(0.96f, 0.14f), new PointF(0.90f, 0.36f), new PointF(0.86f, 0.50f) });
                    attackers.AddRange(new PointF[] { new PointF(0.86f, 0.50f), new PointF(0.90f, 0.42f), new PointF(0.88f, 0.58f), new PointF(0.82f, 0.38f), new PointF(0.80f, 0.62f) });
                    defenders.AddRange(new PointF[] { new PointF(0.84f, 0.44f), new PointF(0.90f, 0.54f), new PointF(0.86f, 0.62f), new PointF(0.78f, 0.50f) });
                    break;
            }

            Scene scene = new Scene();
            scene.Kind = kind;
            foreach (PointF point in path)
                scene.BallPath.Add(Jitter(point));
            foreach (PointF point in attackers)
            {
                PointF p = Jitter(point);
                scene.Players.Add(new ScenePlayer { TeamId = attackerTeamId, Role = "attacker", X = p.X, Y = p.Y });
            }
            foreach (PointF point in defenders)
            {
                PointF p = Jitter(point);
                scene.Players.Add(new ScenePlayer { TeamId = defenderTeamId, Role = "defender", X = p.X, Y = p.Y });
            }
            scene.Players.Add(new ScenePlayer { TeamId = defenderTeamId, Role = "keeper", X = 0.95f, Y = 0.5f });
            scene.Shot = scene.BallPath[scene.BallPath.Count - 1];
            return scene;
        }

        private PointF Jitter(PointF point)
        {
            return new PointF(
                (float)Clamp(point.X + (Rand.NextDouble() - 0.5) * 0.05, 0.04, 0.96),
                (float)Clamp(point.Y + (Rand.NextDouble() - 0.5) * 0.05, 0.04, 0.96));
        }
    }
}
