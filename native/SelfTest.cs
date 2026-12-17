using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace FiveLeagues
{
    public static class SelfTest
    {
        public static void Run(string outputDir)
        {            StringBuilder log = new StringBuilder();
            string tracePath = Path.Combine(outputDir, "trace.log");
            try
            {
                Directory.CreateDirectory(outputDir);
                Storage.Root = Path.Combine(outputDir, "storage");
                Directory.CreateDirectory(Storage.Root);
                File.WriteAllText(tracePath, "start\n");

                World world = Data.LoadWorld();
                Trace(tracePath, "world");
                log.AppendLine("version=" + AppInfo.Version);
                log.AppendLine("teams=" + world.Teams.Count);
                log.AppendLine("players=" + world.PlayerById.Count);
                log.AppendLine(Newsroom.SelfCheck());
                if (world.Teams.Count < 96) throw new Exception("球队数量异常");
                if (world.PlayerById.Count < 2000) throw new Exception("球员数量异常");

                TestAccounts(outputDir, log);
                TestAppSettings(outputDir, log);
                TestDataLocation(outputDir, log);
                TestClubSystems(Data.LoadWorld(), outputDir, log);
                TestStorageResilience(Data.LoadWorld(), outputDir, log);
                TestTransferIntegrity(Data.LoadWorld(), log);
                TestExploitGuards(Data.LoadWorld(), log);

                SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
                log.AppendLine("roundDates=" + save.RoundDates.Count + " first=" + (save.RoundDates.Count > 0 ? save.RoundDates[0] : "-"));
                log.AppendLine("round1=" + Career.RoundDate(save, 1).ToString("yyyy-MM-dd"));
                if (Career.TotalRounds(save) != 38) throw new Exception("西甲应为 38 轮");
                if (save.Fixtures.Count != 380) throw new Exception("西甲应为 380 场");
                log.AppendLine("fixtures=" + save.Fixtures.Count + " rounds=" + Career.TotalRounds(save));

                // 赛程日历：周中轮次 + 因杯赛/欧战改期 + 真实休息天数。
                int midweekRounds = save.RoundDates.Count(d =>
                {
                    DateTime parsed;
                    return DateTime.TryParse(d, out parsed) && parsed.DayOfWeek == DayOfWeek.Wednesday;
                });
                int rescheduled = save.Fixtures.Count(f => !string.IsNullOrEmpty(f.Note) && f.Note.StartsWith("改期"));
                int tightest = 99;
                string tightestInfo = "";
                foreach (Fixture candidate in save.Fixtures)
                {
                    foreach (string teamId in new string[] { candidate.HomeId, candidate.AwayId })
                    {
                        int rest = SeasonCalendar.RestDays(save, teamId, candidate.Date);
                        if (rest < tightest)
                        {
                            tightest = rest;
                            tightestInfo = "第 " + candidate.Round + " 轮 " + candidate.Date + " " + teamId;
                        }
                    }
                }
                log.AppendLine("midweekRounds=" + midweekRounds + " rescheduled=" + rescheduled +
                    " tightestRest=" + tightest + " (" + tightestInfo + ")");
                if (midweekRounds != 5) throw new Exception("周中联赛轮次数量异常：" + midweekRounds);
                if (rescheduled < 10) throw new Exception("杯赛/欧战没有造成联赛改期");
                if (tightest < 3) throw new Exception("出现三天以内两赛：" + tightestInfo);
                if (tightest > 5) throw new Exception("赛程不够密集，没有形成三天两赛：" + tightest);

                int seasonGuard = 0;
                while (!Career.SeasonComplete(save) && seasonGuard++ < 60)
                {
                    Fixture fixture = Career.NextUserFixture(save);
                    if (fixture == null) break;
                    int round = fixture.Round;
                    Team home = world.Team(fixture.HomeId);
                    Team away = world.Team(fixture.AwayId);
                    int seed = Career.SeedFor(save, round, fixture.HomeId, fixture.AwayId);
                    MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                        home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed),
                        away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17), seed,
                        home.Id == save.TeamId ? save.Lineup : null,
                        away.Id == save.TeamId ? save.Lineup : null);
                    Career.SimulateRound(world, save, result, fixture);

                    if (round == 1)
                    {
                        int reports = save.NewsArticles.Count(a => a.Category == "比赛" && a.Round == 1);
                        int fanPosts = save.NewsArticles.Count(a => a.Category == "球迷" && a.Round == 1);
                        int pressers = save.NewsArticles.Count(a => a.Category == "发布会" && a.Round == 1);
                        NewsArticle sampleFan = save.NewsArticles.FirstOrDefault(a => a.Category == "球迷" && a.Round == 1);
                        NewsArticle sampleReport = save.NewsArticles.FirstOrDefault(a => a.Category == "比赛" && a.Round == 1);
                        if (reports < 10) throw new Exception("AI 新闻没有覆盖全联赛：" + reports);
                        if (fanPosts < 10) throw new Exception("AI 看台新闻数量异常：" + fanPosts);
                        if (pressers < 1) throw new Exception("玩家赛后没有发布会文章");
                        if (sampleFan == null || sampleFan.Comments == null || sampleFan.Comments.Count < 4)
                            throw new Exception("球迷评价没有生成");
                        if (sampleFan.Comments.Any(c => string.IsNullOrEmpty(c.Author) ||
                            string.IsNullOrEmpty(c.Handle) || string.IsNullOrEmpty(c.Text)))
                            throw new Exception("球迷评论字段不完整");
                        if (sampleFan.Comments.Select(c => c.Author).Distinct().Count() != sampleFan.Comments.Count)
                            throw new Exception("同一篇文章的球迷昵称重复");
                        if (sampleReport == null || sampleReport.Quotes == null || sampleReport.Quotes.Count < 2)
                            throw new Exception("战报没有赛后引语");
                        if (save.NewsArticles.Any(a => a.Title.Contains("{") || a.Body.Contains("{") ||
                            a.Paragraphs.Any(p => p.Contains("{"))))
                            throw new Exception("新闻文案中出现未替换占位符");
                        if (!save.NewsArticles.Any(a => a.Category == "综述" && a.Round == 1))
                            throw new Exception("没有生成第 1 轮综述");
                        log.AppendLine("newsroomR1=reports:" + reports + " fans:" + fanPosts +
                            " press:" + pressers + " sampleComments:" + sampleFan.Comments.Count +
                            " quotes:" + sampleReport.Quotes.Count + " headline=" + sampleReport.Title);
                    }
                    if (round == 4)
                    {
                        log.AppendLine("intlAfterR4=" + save.InternationalDuty.Count +
                            " own=" + InternationalEngine.Duty(save).Count + " pending=" + save.InternationalPending);
                        if (!save.InternationalPending) throw new Exception("第 4 轮结束后没有开启国际比赛日窗口");
                        if (InternationalEngine.Duty(save).Count == 0) throw new Exception("没有自家球员被国家队征召");
                        if (save.InternationalLines.Count < 2) throw new Exception("没有生成国家队战报");
                    }
                    if (round == 5)
                    {
                        if (save.InternationalPending) throw new Exception("第 5 轮开赛后国脚没有归队");
                        if (save.InternationalRound != 5) throw new Exception("国际比赛日窗口轮次记录异常");
                    }
                }

                if (!Career.SeasonComplete(save)) throw new Exception("赛季未完成");
                List<TableRow> table = Engine.BuildTable(world, save);
                int totalPlayed = table.Sum(r => r.Played);
                if (totalPlayed != 760) throw new Exception("总场次异常：" + totalPlayed);
                int championPoints = table[0].Points;
                int goals = table.Sum(r => r.GoalsFor);
                double avgGoals = goals / 380.0;
                log.AppendLine("championPoints=" + championPoints);
                log.AppendLine("avgGoals=" + avgGoals.ToString("0.00"));
                log.AppendLine("champion=" + world.Team(table[0].TeamId).Name);
                log.AppendLine("assists=" + save.Assists.Count + " yellow=" + save.YellowCards.Count +
                    " cleanSheets=" + save.CleanSheets.Count + " aiTransfers=" + save.AiTransfers.Count +
                    " unhappy=" + save.Unhappy.Count + " transferRequests=" + save.TransferRequests.Count +
                    " news=" + save.NewsArticles.Count);
                if (championPoints < 65 || championPoints > 100) throw new Exception("冠军积分异常");
                if (avgGoals < 2.0 || avgGoals > 3.4) throw new Exception("场均进球异常");

                // 升降级：让皇马全败，验证从西甲降到西乙并重建赛程。
                World promotionWorld = Data.LoadWorld();
                SaveGame relegation = Career.NewCareer(promotionWorld, "laliga", "real-madrid");
                foreach (Fixture fixture in relegation.Fixtures)
                {
                    fixture.Played = true;
                    bool userHome = fixture.HomeId == relegation.TeamId;
                    fixture.HomeGoals = userHome ? 0 : 3;
                    fixture.AwayGoals = userHome ? 3 : 0;
                }
                if (Career.SeasonFullyComplete(relegation))
                    throw new Exception("杯赛/欧冠未完成，赛季不应被视为完全结束");
                if (Career.StartNextSeason(promotionWorld, relegation))
                    throw new Exception("杯赛/欧冠未完成时不应该开启新赛季");
                // 该测试只验证升降级，直接收尾杯赛和欧冠避免重跑整项赛事。
                relegation.Cup.Finished = true;
                relegation.Cup.Champion = "test-cup";
                relegation.Europe.Finished = true;
                relegation.Europe.Champion = "test-europe";
                if (!Career.StartNextSeason(promotionWorld, relegation))
                    throw new Exception("所有赛事结束后仍无法开启新赛季");
                if (relegation.LeagueId != "laliga2") throw new Exception("降级后没有进入西乙");
                if (promotionWorld.Team("real-madrid").LeagueId != "laliga2") throw new Exception("降级球队联赛未更新");
                log.AppendLine("relegation=ok league=" + relegation.LeagueId);

                // 位置适配：中卫打中锋应该显著低于本职。
                double fit = Positions.Fit("CB", "ST");
                if (fit >= 0.7) throw new Exception("位置适配系数异常");
                log.AppendLine("fit CB->ST=" + fit);

                Trace(tracePath, "engine");
                TestCupReplay(log);
                TestCompetitionStructure(log);
                TestCalendarSafety(log);
                TestCompetitionRest(log);
                TestNewsSemantics(log);
                TestEnglishSchedule(log);
                TestTrainingModel(log);
                TestDecisionPacing(log);
                TestGoalPacing(log);
                TestRelations(log);
                TestLineupFallback(log);
                TestAbsenceAging(log);
                TestMatchAppearances(log);
                TestFanBlockPostponement(log);
                TestFanCrisis(log);
                TestStreaksAndSacking(log);
                TestMatchOrder(log);
                TestLeagueLife(log);
                RunScreens(world, outputDir, log);
                Trace(tracePath, "screens");
                log.AppendLine("RESULT=OK");
                File.WriteAllText(Path.Combine(outputDir, "selftest.log"), log.ToString(), Encoding.UTF8);
            }
            catch (Exception error)
            {
                Trace(tracePath, "FAIL " + error.ToString());
                log.AppendLine("RESULT=FAIL");
                log.AppendLine(error.ToString());
                File.WriteAllText(Path.Combine(outputDir, "selftest.log"), log.ToString(), Encoding.UTF8);
                throw;
            }
        }

        /// <summary>体能/训练策略对照：同样阵容、同样赛程，只用训练计划不同，跑整季看结果差异。</summary>
        public static void BalanceReport(string path)
        {
            StringBuilder log = new StringBuilder();
            try
            {
                RunBalance(log);
            }
            catch (Exception error)
            {
                log.AppendLine("ERROR " + error);
            }
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
        }

        private static void RunBalance(StringBuilder log)
        {
            string[] plans = { "rest", "recovery", "balanced", "intense", "smart" };
            string[] labels = { "放假（不训练）", "恢复优先", "平衡训练", "高强度训练", "按赛程调整（智能）" };
            int seasons = 3;
            log.AppendLine("球队：皇家马德里 · 西甲 2026/27 · 同样阵容、同样赛程、同样随机种子 · " + seasons + " 个赛季取平均");
            log.AppendLine("计划,平均积分,平均进球,平均失球,平均排名,平均体能,平均状态,平均战力系数,平均受伤人次,主力攻击,主力防守");
            for (int i = 0; i < plans.Length; i++)
            {
                double points = 0, goalsFor = 0, goalsAgainst = 0, position = 0, fitness = 0, sharpness = 0;
                double factor = 0, injuries = 0, attack = 0, defense = 0;
                for (int season = 0; season < seasons; season++)
                {
                    World world = Data.LoadWorld();
                    SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
                    save.TrainingPlan = plans[i];
                    HashSet<string> injured = new HashSet<string>();
                    double factorSum = 0;
                    int factorCount = 0;
                    int guard = 0;
                    while (!Career.SeasonComplete(save) && guard++ < 60)
                    {
                        Fixture fixture = Career.NextUserFixture(save);
                        if (fixture == null) break;
                        if (plans[i] == "smart") save.TrainingPlan = SmartPlan(save, fixture, world.Team(save.TeamId));
                        foreach (Player player in world.Team(save.TeamId).Players)
                        {
                            factorSum += ClubEngine.ReadinessFactor(ClubEngine.FitnessFor(save, player),
                                ClubEngine.SharpnessFor(save, player));
                            factorCount++;
                        }
                        Team home = world.Team(fixture.HomeId);
                        Team away = world.Team(fixture.AwayId);
                        int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
                        MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                            home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed),
                            away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17), seed,
                            home.Id == save.TeamId ? save.Lineup : null,
                            away.Id == save.TeamId ? save.Lineup : null);
                        Career.SimulateRound(world, save, result, fixture);
                        foreach (string id in save.InjuryUntil.Keys)
                        {
                            Player ip = world.Player(id);
                            if (ip != null && ip.TeamId == save.TeamId) injured.Add(id);
                        }
                    }
                    List<TableRow> table = Engine.BuildTable(world, save);
                    TableRow row = table.First(r => r.TeamId == save.TeamId);
                    points += row.Points;
                    goalsFor += row.GoalsFor;
                    goalsAgainst += row.GoalsAgainst;
                    position += table.FindIndex(r => r.TeamId == save.TeamId) + 1;
                    Team user = world.Team(save.TeamId);
                    fitness += user.Players.Average(p => ClubEngine.FitnessFor(save, p));
                    sharpness += user.Players.Average(p => ClubEngine.SharpnessFor(save, p));
                    injuries += injured.Count;
                    factor += factorCount == 0 ? 0 : factorSum / factorCount;

                    Team prepared = ClubEngine.PrepareTeam(save, user);
                    TeamRating rating = Engine.RateTeam(prepared, save.Tactics);
                    attack += rating.Attack;
                    defense += rating.Defense;
                }
                log.AppendLine(labels[i] + "," +
                    (points / seasons).ToString("0.0") + "," +
                    (goalsFor / seasons).ToString("0.0") + "," +
                    (goalsAgainst / seasons).ToString("0.0") + "," +
                    (position / seasons).ToString("0.0") + "," +
                    (fitness / seasons).ToString("0.0") + "," +
                    (sharpness / seasons).ToString("0.0") + "," +
                    (factor / seasons).ToString("0.000") + "," +
                    (injuries / seasons).ToString("0.0") + "," +
                    (attack / seasons).ToString("0.0") + "," +
                    (defense / seasons).ToString("0.0"));
            }
        }
        /// <summary>“会管理”的玩家：赛程密集或体能低就恢复，有整周且状态不足就上强度，其余平衡。</summary>
        private static string SmartPlan(SaveGame save, Fixture fixture, Team team)
        {
            int rest = SeasonCalendar.RestDays(save, save.TeamId, fixture.Date);
            double average = 0;
            double sharpness = 0;
            int count = 0;
            foreach (Player player in team.Players)
            {
                average += ClubEngine.FitnessFor(save, player);
                sharpness += ClubEngine.SharpnessFor(save, player);
                count++;
            }
            if (count > 0) { average /= count; sharpness /= count; }
            if (rest <= 3 || average < 70) return "recovery";
            if (rest >= 6 && sharpness < 75) return "intense";
            return "balanced";
        }

        /// <summary>每场暂停指挥的次数与类型抽样：用来确认“一场 1-2 次、每场不一样”。</summary>
        public static void DecisionReport(string path, int matches)
        {
            StringBuilder log = new StringBuilder();
            log.AppendLine("比赛数," + matches);
            log.AppendLine("场次,暂停次数,类型,分钟");
            List<string> counts = new List<string>();
            List<string> allTypes = new List<string>();
            foreach (string line in DecisionSamples(matches, true))
            {
                log.AppendLine(line);
                string[] parts = line.Split(',');
                counts.Add(parts[1]);
                allTypes.AddRange(parts[2].Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries));
            }
            log.AppendLine("合计类型分布：" + string.Join(" ", allTypes.GroupBy(t => t).Select(g => g.Key + "=" + g.Count()).ToArray()));
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
        }

        /// <summary>抽样跑若干场比赛，返回“场次,次数,类型,分钟”。</summary>
        private static List<string> DecisionSamples(int matches, bool includeMinutes)
        {
            List<string> rows = new List<string>();
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team user = world.Team(save.TeamId);
            // 模拟赛季中段：主力体能偏低，替补充足，这样“体能告急”才有机会出现。
            foreach (Player player in user.Players)
                save.Fitness[player.Id] = player.Overall >= 84 ? 56 : 88;

            for (int i = 0; i < matches; i++)
            {
                int round = (i % 30) + 1;
                Fixture fixture = save.Fixtures.First(f => f.Round == round && f.Involves(save.TeamId));
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                Tactics homeTactics = home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, 100 + i);
                Tactics awayTactics = away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, 200 + i);
                MatchState state = new MatchState(ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                    homeTactics, awayTactics,
                    ClubEngine.MatchLineup(save, home, homeTactics), ClubEngine.MatchLineup(save, away, awayTactics),
                    Career.SeedFor(save, round, fixture.HomeId, fixture.AwayId), true, save.TeamId, save.FanSupport);
                state.Weather = Career.WeatherFor(round, fixture.HomeId);
                state.Referee = Career.RefereeFor(round, fixture.HomeId);
                state.ControlledMorale = save.Morale;
                foreach (Player player in home.Players) state.Fitness[player.Id] = ClubEngine.FitnessFor(save, player);
                foreach (Player player in away.Players) state.Fitness[player.Id] = ClubEngine.FitnessFor(save, player);

                List<string> types = new List<string>();
                List<string> minutes = new List<string>();
                int guard = 0;
                while (!state.Finished && guard++ < 200)
                {
                    state.PlayMinutes(state.LastMinute);
                    while (state.Pending != null)
                    {
                        types.Add(state.Pending.Type);
                        minutes.Add(state.Pending.Minute.ToString());
                        state.ResolvePending(state.DefaultChoice());
                    }
                }
                rows.Add((i + 1) + "," + types.Count + "," + string.Join("/", types.ToArray()) + "," +
                    string.Join("/", minutes.ToArray()));
            }
            return rows;
        }

        /// <summary>进球节奏：同一分钟不能结算两次，5 分钟内也不该连着进好几个。</summary>
        private static void TestGoalPacing(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            int duplicate = 0;
            int bursts = 0;
            int total = 0;
            for (int i = 0; i < 20; i++)
            {
                Fixture fixture = save.Fixtures[i % save.Fixtures.Count];
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId) + i * 3301;
                MatchResultData result = Career.PlayQuick(world, home, away,
                    Career.AiTactics(home, seed), Career.AiTactics(away, seed + 17), seed);
                List<int> goals = result.Events.Where(e => e.Type == "goal").Select(e => e.Minute).OrderBy(m => m).ToList();
                total += goals.Count;
                for (int k = 1; k < goals.Count; k++)
                    if (goals[k] == goals[k - 1]) duplicate++;
                for (int start = 0; start < 90; start += 5)
                    if (goals.Count(m => m >= start && m < start + 5) >= 3) bursts++;
            }
            log.AppendLine("goalPacing matches=20 goals=" + (total / 20.0).ToString("0.00") +
                " duplicateMinute=" + duplicate + " threeIn5=" + bursts);
            if (duplicate > 0) throw new Exception("同一分钟结算了两次进球：" + duplicate);
            if (bursts > 2) throw new Exception("5 分钟内进 3 球的情况太多：" + bursts);
        }

        /// <summary>关系系统自测：压力→阶梯→记忆→承诺。</summary>
        private static void TestRelations(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team team = world.Team(save.TeamId);
            Relations.EnsureCaptain(save, team);
            if (string.IsNullOrEmpty(save.CaptainId)) throw new Exception("没有选出队长");

            Player star = team.Players.OrderByDescending(p => p.Overall).First();
            ActorState actor = Relations.Ensure(save, star, team);

            // 1) 承诺兑现 → 信任上升
            int before = actor.Trust;
            actor.PromisedRound = 5;
            save.CurrentRound = 5;
            save.LastLineup = new List<string> { star.Id };
            Relations.Weekly(world, save);
            if (actor.Trust <= before) throw new Exception("兑现承诺后信任没有上升：" + before + " -> " + actor.Trust);
            log.AppendLine("promiseKept trust=" + before + "->" + actor.Trust);

            // 2) 承诺失信 → 信任下降、记一次失信
            before = actor.Trust;
            int broken = actor.BrokenPromises;
            actor.PromisedRound = 6;
            save.CurrentRound = 6;
            List<string> others = team.Players.Where(p => p.Id != star.Id).Select(p => p.Id).Take(11).ToList();
            save.LastLineup = others;
            save.Lineup = others;
            Relations.Weekly(world, save);
            if (actor.Trust >= before) throw new Exception("失信后信任没有下降");
            if (actor.BrokenPromises != broken + 1) throw new Exception("失信次数没有累计");
            log.AppendLine("promiseBroken trust=" + before + "->" + actor.Trust + " broken=" + actor.BrokenPromises);

            // 3) 主力长期不首发 → 升到 1 级，且不会跳级
            Player benched = team.Players.OrderByDescending(p => p.Overall).Take(11).Last();
            ActorState benchActor = Relations.Ensure(save, benched, team);
            int level = 0;
            int jumps = 0;
            for (int round = 10; round < 26; round++)
            {
                save.CurrentRound = round;
                save.LastLineup = team.Players.Where(p => p.Id != benched.Id).Take(11).Select(p => p.Id).ToList();
                save.Lineup = save.LastLineup;
                save.MissedRounds[benched.Id] = round - 9;
                foreach (string id in team.Players.Select(p => p.Id))
                    if (save.Unhappy.Contains(id)) save.Unhappy.Remove(id);
                Relations.Weekly(world, save);
                if (benchActor.Level > level + 1) jumps++;
                level = benchActor.Level;
            }
            log.AppendLine("benchedLevel=" + level + " level=" + Relations.LevelName(level) + " jumps=" + jumps);
            if (level < 1) throw new Exception("主力长期不首发却没有产生不满");
            if (jumps > 0) throw new Exception("行动等级出现了跳级");

            // 4) 安抚能降压力
            int pressureBefore = Relations.Pressure(save, team, benched);
            Relations.Talk(world, save, benched, "comfort");
            int pressureAfter = Relations.Pressure(save, team, benched);
            log.AppendLine("comfort pressure=" + pressureBefore + "->" + pressureAfter);
            if (pressureAfter >= pressureBefore) throw new Exception("安抚没有降低压力");

            // 5) 全联赛不满意名单不能算成本队人数（更衣室顶栏曾显示 1113 人）。
            Team rival = world.Team("barcelona");
            if (rival != null && rival.Players.Count > 0)
            {
                int teamUnhappy = ClubEngine.UnhappyCount(save, team);
                int teamRequests = ClubEngine.TransferRequestCount(save, team);
                Player rivalPlayer = rival.Players[0];
                if (!save.Unhappy.Contains(rivalPlayer.Id)) save.Unhappy.Add(rivalPlayer.Id);
                if (!save.TransferRequests.Contains(rivalPlayer.Id)) save.TransferRequests.Add(rivalPlayer.Id);
                if (ClubEngine.UnhappyCount(save, team) != teamUnhappy)
                    throw new Exception("对手的不满意球员被算进了本队人数");
                if (ClubEngine.TransferRequestCount(save, team) != teamRequests)
                    throw new Exception("对手的转会申请被算进了本队人数");
                log.AppendLine("teamUnhappyCount=ok local=" + teamUnhappy + " global=" + save.Unhappy.Count);
            }
        }

        /// <summary>关系对照：从不处理 vs 正常处理，跑一个赛季看更衣室。</summary>
        public static void RelationsReport(string path)
        {
            StringBuilder log = new StringBuilder();
            log.AppendLine("球队：皇家马德里 · 西甲 2026/27 · 同样阵容与种子");
            log.AppendLine("策略,积分,最高不满等级,出现过的最高级别,转会申请,平均信任,平均士气,安抚次数");
            string[] policies = { "cold", "engaged" };
            string[] labels = { "从不处理", "按需处理" };
            for (int i = 0; i < policies.Length; i++)
            {
                World world = Data.LoadWorld();
                SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
                save.TrainingPlan = "balanced";
                Team team = world.Team(save.TeamId);
                int talks = 0;
                int maxLevel = 0;
                int transfers = 0;
                int guard = 0;
                while (!Career.SeasonComplete(save) && guard++ < 60)
                {
                    Fixture fixture = Career.NextUserFixture(save);
                    if (fixture == null) break;
                    if (policies[i] == "engaged")
                    {
                        // 每周看一眼：有 1 级以上不满就安抚
                        foreach (Player player in team.Players.ToList())
                        {
                            ActorState actor = Relations.ActorOf(save, player.Id);
                            if (actor == null || actor.Level < 1) continue;
                            Relations.Talk(world, save, player, "comfort");
                            talks++;
                        }
                    }
                    Team home = world.Team(fixture.HomeId);
                    Team away = world.Team(fixture.AwayId);
                    int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
                    MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                        home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed),
                        away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17), seed,
                        home.Id == save.TeamId ? save.Lineup : null,
                        away.Id == save.TeamId ? save.Lineup : null);
                    Career.SimulateRound(world, save, result, fixture);
                    foreach (ActorState actor in save.Actors.Values)
                    {
                        if (team.Players.All(p => p.Id != actor.Id)) continue;
                        if (actor.Level > maxLevel) maxLevel = actor.Level;
                    }
                }
                List<TableRow> table = Engine.BuildTable(world, save);
                TableRow row = table.First(r => r.TeamId == save.TeamId);
                List<ActorState> ownActors = save.Actors.Values.Where(a => team.Players.Any(p => p.Id == a.Id)).ToList();
                foreach (ActorState actor in ownActors)
                    if (actor.Level >= 5) transfers++;
                double trust = ownActors.Count == 0 ? 0 : ownActors.Average(a => a.Trust);
                double morale = team.Players.Average(p => ClubEngine.MoraleFor(save, p));
                log.AppendLine(labels[i] + "," + row.Points + "," + maxLevel + "," + Relations.LevelName(maxLevel) + "," +
                    transfers + "," + trust.ToString("0.0") + "," + morale.ToString("0.0") + "," + talks);
            }
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
        }
        /// <summary>三连败触发球迷延期后，赛季必须还能正常打完（不能把其他队那轮比赛漏掉）。</summary>
        private static void TestFanBlockPostponement(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            bool moved = false;
            int guard = 0;
            while (!Career.SeasonComplete(save) && guard++ < 55)
            {
                Fixture fixture = Career.NextUserFixture(save);
                if (fixture == null) break;
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
                MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                    home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed),
                    away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17), seed,
                    home.Id == save.TeamId ? save.Lineup : null,
                    away.Id == save.TeamId ? save.Lineup : null);
                // 强制主队输球，制造三连败；本测试只验证延期，避免被新的董事会解雇流程中断。
                if (fixture.HomeId == save.TeamId) { result.HomeGoals = 0; result.AwayGoals = 1; }
                else { result.HomeGoals = 1; result.AwayGoals = 0; }
                save.Confidence = 100;
                Career.SimulateRound(world, save, result, fixture);
                if (save.Fixtures.Any(f => f.Round > 38)) moved = true;
            }
            log.AppendLine("fanBlock moved=" + moved + " complete=" + Career.SeasonComplete(save) +
                " played=" + save.Fixtures.Count(f => f.Played) + " totalRounds=" + Career.TotalRounds(save));
            if (!moved) throw new Exception("测试没有触发球迷堵大巴延期");
            if (!Career.SeasonComplete(save))
                throw new Exception("延期后赛季没有完成，剩余 " + save.Fixtures.Count(f => !f.Played) + " 场");
            if (save.Fixtures.Count(f => f.Played) != 380) throw new Exception("延期后比赛总数异常");
        }
        /// <summary>豪门长期深陷降级区会触发球迷堵大巴。</summary>
        private static void TestFanCrisis(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "pl", "man-united");
            if (save.ObjectiveRank > 6) throw new Exception("曼联赛季目标异常，无法验证豪门危机：" + save.ObjectiveRank);
            int fansBefore = save.FanSupport;
            for (int round = 1; round <= 8; round++)
            {
                foreach (Fixture fixture in save.Fixtures.Where(f => f.Round == round))
                {
                    fixture.Played = true;
                    if (fixture.Involves(save.TeamId))
                    {
                        bool home = fixture.HomeId == save.TeamId;
                        fixture.HomeGoals = home ? 0 : 1;
                        fixture.AwayGoals = home ? 1 : 0;
                    }
                    else
                    {
                        fixture.HomeGoals = 0;
                        fixture.AwayGoals = 0;
                    }
                }
            }
            save.CurrentRound = 8;
            int position = Career.UserPosition(world, save);
            if (position < 18) throw new Exception("测试没有把曼联放到降级区：" + position);
            bool hasNext = Career.NextUserFixture(save) != null;
            bool triggered = ClubEngine.CheckFanCrisis(world, save);
            if (!triggered) throw new Exception("曼联跌入降级区后没有触发球迷堵大巴：position=" + position +
                " objective=" + save.ObjectiveRank + " season=" + save.Season +
                " fanBlock=" + save.FanBlockSeason + " round=" + save.CurrentRound + " next=" + hasNext);
            if (save.FanBlockSeason != save.Season) throw new Exception("球迷危机没有记录赛季");
            if (!save.Fixtures.Any(f => f.Involves(save.TeamId) && f.Postponed))
                throw new Exception("球迷危机没有延期下一场联赛");
            if (save.FanSupport != Math.Max(0, fansBefore - 5))
                throw new Exception("球迷危机支持度变化异常：" + fansBefore + "->" + save.FanSupport);
            if (!save.Messages.Any(m => m.Subject == "球迷围堵球队大巴，比赛延期"))
                throw new Exception("球迷危机没有生成收件箱事件");
            log.AppendLine("fanCrisis=ok position=" + position + " objective=" + save.ObjectiveRank +
                " fan=" + fansBefore + "->" + save.FanSupport);
        }

        /// <summary>下一场正式比赛按日期在联赛、杯赛、欧冠之间排序。</summary>
        private static void TestMatchOrder(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            UserMatchInfo first = Career.NextUserMatch(world, save);
            if (first == null || !first.IsLeague || first.Fixture == null || first.Fixture.Round != 1)
                throw new Exception("赛季开始时下一场不是联赛第 1 轮");
            for (int i = 0; i < 3; i++)
            {
                Fixture fixture = Career.NextUserFixture(save);
                if (fixture == null) throw new Exception("找不到下一场联赛");
                MatchResultData result = PlayQuickForTest(world, save, fixture);
                Career.SimulateRound(world, save, result, fixture);
            }
            UserMatchInfo europe = Career.NextUserMatch(world, save);
            if (europe == null || !europe.IsEurope)
                throw new Exception("联赛第 3 轮之后下一场不是欧冠：" + (europe != null ? europe.Competition + " " + europe.Date : "none"));
            MatchResultData euroResult = PlayQuickForTest(world, save, europe.Fixture);
            EuropeEngine.ApplyUserResult(world, save, europe.Fixture, euroResult);
            UserMatchInfo next = Career.NextUserMatch(world, save);
            if (next == null || !next.IsLeague || next.Fixture.Round != 4)
                throw new Exception("欧冠结束后下一场不是联赛第 4 轮：" +
                    (next != null ? next.Competition + " " + next.Stage : "none"));
            log.AppendLine("matchOrder=联赛第1轮->欧冠" + europe.Stage + "->联赛第4轮");
        }

        /// <summary>跨赛事连胜/连败事件、更多连败事件与董事会解雇。</summary>
        private static void TestStreaksAndSacking(StringBuilder log)
        {
            World world = Data.LoadWorld();

            SaveGame wins = Career.NewCareer(world, "laliga", "real-madrid");
            string[] winComps = { "联赛", "国内杯赛", "欧冠", "联赛", "国内杯赛", "欧冠" };
            for (int i = 0; i < winComps.Length; i++)
                ProcessFakeMatch(world, wins, winComps[i], "测试第 " + (i + 1) + " 场",
                    "2026-09-0" + (i + 1), 2, 0);
            if (ClubEngine.CurrentStreak(wins, "W") != 6) throw new Exception("跨赛事连胜计数错误：" + ClubEngine.CurrentStreak(wins, "W"));
            if (wins.FormResults.Select(r => r.Competition).Distinct().Count() < 3)
                throw new Exception("战绩链没有覆盖联赛、杯赛和欧冠");
            if (wins.SponsorOffers.Count == 0) throw new Exception("跨赛事三连胜没有触发赞助报价");
            if (wins.WinStreakMilestone != 6) throw new Exception("连胜里程碑异常：" + wins.WinStreakMilestone);
            foreach (string subject in new string[] { "四连胜：董事会公开表扬", "五连胜：看台气氛升温", "六连胜：董事会提高评价" })
                if (!wins.Messages.Any(m => m.Subject == subject))
                    throw new Exception("缺少连胜事件：" + subject);
            log.AppendLine("streakWin6=ok offers=" + wins.SponsorOffers.Count + " milestone=" + wins.WinStreakMilestone);

            SaveGame losses = Career.NewCareer(world, "laliga", "real-madrid");
            for (int i = 0; i < 8; i++)
                ProcessFakeMatch(world, losses, i % 2 == 0 ? "国内杯赛" : "欧冠", "测试第 " + (i + 1) + " 场",
                    "2026-09-0" + (i + 1), 0, 1);
            if (!losses.Sacked) throw new Exception("连续 8 场失利后董事会没有解雇");
            if (losses.Phase != "sacked") throw new Exception("解雇后阶段异常：" + losses.Phase);
            if (losses.LossStreakMilestone < 8) throw new Exception("连败里程碑没有推进：" + losses.LossStreakMilestone);
            foreach (string subject in new string[] {
                "三连败：董事会发出警告", "四连败：董事会召开紧急会议", "五连败：看台要求回应",
                "六连败：董事会最后通牒", "董事会决定与你解约" })
                if (!losses.Messages.Any(m => m.Subject == subject))
                    throw new Exception("缺少连败事件：" + subject);
            if (!losses.Messages.Any(m => m.Subject.StartsWith("连败不止：")))
                throw new Exception("缺少 7 连败及以后的持续连败事件");
            Storage.Save(losses);
            SaveGame firedReload = Storage.Load();
            if (firedReload == null || !firedReload.Sacked || firedReload.SackedReason != losses.SackedReason)
                throw new Exception("解雇状态没有从存档恢复");
            log.AppendLine("streakLoss8=sacked confidence=" + losses.Confidence +
                " milestone=" + losses.LossStreakMilestone + " reason=" + losses.SackedReason);

            SaveGame euro = Career.NewCareer(world, "laliga", "real-madrid");
            ProcessFakeMatch(world, euro, "联赛", "第 10 轮", "2026-10-03", 2, 0);
            ProcessFakeMatch(world, euro, "联赛", "第 11 轮", "2026-10-10", 2, 0);
            Fixture euroFixture = EuropeEngine.UserFixture(world, euro);
            if (euroFixture == null) throw new Exception("欧冠赛程里没有找到玩家比赛");
            MatchResultData euroResult = PlayQuickForTest(world, euro, euroFixture);
            euroResult.Events.Clear();
            bool euroHome = euroFixture.HomeId == euro.TeamId;
            euroResult.HomeGoals = euroHome ? 2 : 0;
            euroResult.AwayGoals = euroHome ? 0 : 2;
            EuropeEngine.ApplyUserResult(world, euro, euroFixture, euroResult);
            if (euro.FormResults.Count == 0 || euro.FormResults[0].Competition != "欧冠")
                throw new Exception("欧冠结果没有进入战绩链");
            if (euro.SponsorOffers.Count == 0) throw new Exception("联赛两胜加欧冠一胜没有触发三连胜");
            log.AppendLine("formEurope=" + euro.FormResults[0].Competition + " outcome=" + euro.FormResults[0].Outcome +
                " offers=" + euro.SponsorOffers.Count);

            SaveGame cup = Career.NewCareer(world, "laliga", "real-madrid");
            ProcessFakeMatch(world, cup, "联赛", "第 10 轮", "2026-10-03", 2, 0);
            ProcessFakeMatch(world, cup, "联赛", "第 11 轮", "2026-10-10", 2, 0);
            Fixture cupFixture = CupEngine.UserFixture(world, cup);
            if (cupFixture == null) throw new Exception("杯赛赛程里没有找到玩家比赛");
            MatchResultData cupResult = PlayQuickForTest(world, cup, cupFixture);
            cupResult.Events.Clear();
            bool cupHome = cupFixture.HomeId == cup.TeamId;
            cupResult.HomeGoals = cupHome ? 2 : 0;
            cupResult.AwayGoals = cupHome ? 0 : 2;
            CupEngine.ApplyUserResult(world, cup, cupFixture, cupResult);
            if (cup.FormResults.Count == 0 || cup.FormResults[0].Competition != "国内杯赛")
                throw new Exception("杯赛结果没有进入战绩链");
            if (cup.SponsorOffers.Count == 0) throw new Exception("联赛两胜加杯赛一胜没有触发三连胜");
            log.AppendLine("formCup=" + cup.FormResults[0].Competition + " outcome=" + cup.FormResults[0].Outcome +
                " offers=" + cup.SponsorOffers.Count);
        }

        private static void ProcessFakeMatch(World world, SaveGame save, string competition, string stage,
            string date, int goalsFor, int goalsAgainst)
        {
            Fixture fixture = new Fixture();
            fixture.Round = 1;
            fixture.HomeId = save.TeamId;
            fixture.AwayId = "barcelona";
            fixture.HomeGoals = goalsFor;
            fixture.AwayGoals = goalsAgainst;
            fixture.Date = date;
            fixture.Played = true;
            MatchResultData result = new MatchResultData();
            result.HomeId = fixture.HomeId;
            result.AwayId = fixture.AwayId;
            result.HomeGoals = goalsFor;
            result.AwayGoals = goalsAgainst;
            ClubEngine.ProcessUserMatch(world, save, fixture, result, competition, stage,
                goalsFor > goalsAgainst ? "W" : goalsFor == goalsAgainst ? "D" : "L");
        }

        /// <summary>首发有伤停时按位置补人：不能补出两个门将，也不能重复球员。</summary>
        private static void TestLineupFallback(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team team = world.Team(save.TeamId);
            List<Player> xi = Engine.ResolveXI(team, save.Lineup, save.Tactics);
            Player keeper = xi.FirstOrDefault(p => p.Position == "GK");
            Player outfield = xi.FirstOrDefault(p => p.Position == "CB") ?? xi.FirstOrDefault(p => p.Position != "GK");
            if (keeper == null || outfield == null) throw new Exception("测试阵容缺少门将或后卫");

            ClubEngine.ApplyInjury(save, outfield, 14, save.StartDate);
            List<string> replaced = ClubEngine.MatchLineup(save, team, save.Tactics, save.StartDate);
            int keeperCount = replaced.Count(id => { Player p = world.Player(id); return p != null && p.Position == "GK"; });
            log.AppendLine("lineupFallback outfieldInjury gks=" + keeperCount + " count=" + replaced.Count +
                " distinct=" + replaced.Distinct().Count());
            if (replaced.Contains(outfield.Id)) throw new Exception("伤停球员仍然出现在首发");
            if (replaced.Distinct().Count() != replaced.Count) throw new Exception("补位后出现重复球员");
            if (keeperCount != 1) throw new Exception("后卫伤停补位后门将数量异常：" + keeperCount);

            save.InjuryUntil.Remove(outfield.Id);
            save.InjuryStart.Remove(outfield.Id);
            ClubEngine.ApplyInjury(save, keeper, 14, save.StartDate);
            List<string> keeperReplaced = ClubEngine.MatchLineup(save, team, save.Tactics, save.StartDate);
            int keeperCount2 = keeperReplaced.Count(id => { Player p = world.Player(id); return p != null && p.Position == "GK"; });
            log.AppendLine("lineupFallback keeperInjury gks=" + keeperCount2 + " count=" + keeperReplaced.Count);
            if (keeperReplaced.Contains(keeper.Id)) throw new Exception("伤停门将仍然出现在首发");
            if (keeperCount2 != 1) throw new Exception("门将伤停补位后门将数量异常：" + keeperCount2);
        }
        /// <summary>停赛 1 场/伤病 1 周必须让球员真正缺席下一场，再下一场恢复。</summary>
        private static void TestAbsenceAging(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            save.TrainingPlan = "rest";
            Team team = world.Team(save.TeamId);
            Player suspended = world.Player(save.Lineup.First(id => world.Player(id) != null &&
                world.Player(id).Position != "GK"));
            if (suspended == null) throw new Exception("找不到停赛测试球员");
            save.Suspensions[suspended.Id] = 1;
            Fixture fixture = Career.NextUserFixture(save);
            if (fixture == null) throw new Exception("找不到下一场联赛");
            MatchResultData result = PlayQuickForTest(world, save, fixture);
            List<string> userLineup = fixture.HomeId == save.TeamId ? result.HomeLineup : result.AwayLineup;
            if (userLineup.Contains(suspended.Id)) throw new Exception("停赛 1 场的球员仍进入比赛名单");
            Career.SimulateRound(world, save, result, fixture);
            log.AppendLine("suspensionAfterRound=" + ClubEngine.StatusLabel(save, suspended));
            if (!ClubEngine.Available(save, suspended))
                throw new Exception("停赛 1 场后没有在本轮结束恢复：" + ClubEngine.StatusLabel(save, suspended));

            Player injured = world.Player(save.Lineup.First(id => world.Player(id) != null &&
                world.Player(id).Id != suspended.Id && world.Player(id).Position != "GK"));
            if (injured == null) throw new Exception("找不到伤病测试球员");
            Fixture next = Career.NextUserFixture(save);
            if (next == null) throw new Exception("找不到第二场联赛");
            ClubEngine.ApplyInjury(save, injured, 21, next.Date);
            DateTime until;
            if (!DateTime.TryParse(ClubEngine.InjuryUntilText(save, injured.Id), out until))
                throw new Exception("伤病没有写入真实复出日期");
            int fitnessAtInjury = ClubEngine.FitnessFor(save, injured);
            if (fitnessAtInjury > ClubEngine.ReturnFitnessCap(21) || fitnessAtInjury >= 100)
                throw new Exception("伤愈体能上限没有生效：" + fitnessAtInjury);
            if (ClubEngine.Available(save, injured, next.Date))
                throw new Exception("伤病当天仍然可用");
            if (ClubEngine.Available(save, injured, until.AddDays(-1).ToString("yyyy-MM-dd")))
                throw new Exception("复出前一天仍然可用");
            if (!ClubEngine.Available(save, injured, until.ToString("yyyy-MM-dd")))
                throw new Exception("到复出日期仍不可用");
            List<string> nextLineup = ClubEngine.MatchLineup(save, team, save.Tactics, next.Date);
            if (nextLineup.Contains(injured.Id)) throw new Exception("伤停球员仍进入比赛名单");

            MatchResultData nextResult = PlayQuickForTest(world, save, next);
            Career.SimulateRound(world, save, nextResult, next);
            if (ClubEngine.Available(save, injured, until.AddDays(-1).ToString("yyyy-MM-dd")))
                throw new Exception("伤病仍在按轮次自动恢复，而不是按日期恢复");
            if (ClubEngine.FitnessFor(save, injured) != fitnessAtInjury)
                throw new Exception("伤员在恢复期仍然随比赛/替补席恢复体能");
            log.AppendLine("injuryDates until=" + until.ToString("yyyy-MM-dd") +
                " days=21 cap=" + ClubEngine.ReturnFitnessCap(21) + " fitness=" + fitnessAtInjury +
                " stillOutAfterRound=true");
        }

        /// <summary>替补登场和红牌球员也必须计入出场与体能结算，不能只看终场 11 人。</summary>
        private static void TestMatchAppearances(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team home = world.Team(save.TeamId);
            Team away = world.Teams.First(t => t.Id != save.TeamId && t.LeagueId == save.LeagueId);
            Tactics homeTactics = save.Tactics.Clone();
            Tactics awayTactics = Career.AiTactics(away, 5150);
            List<string> xi = ClubEngine.MatchLineup(save, home, homeTactics);
            Player outPlayer = world.Player(xi.First(id => world.Player(id) != null && world.Player(id).Position != "GK"));
            Player inPlayer = home.Players.First(p => !xi.Contains(p.Id) && p.Position != "GK");
            if (outPlayer == null || inPlayer == null) throw new Exception("找不到换人测试球员");

            MatchState state = new MatchState(ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                homeTactics, awayTactics, xi, ClubEngine.MatchLineup(save, away, awayTactics),
                5150, true, save.TeamId, save.FanSupport);
            state.Minute = 60;
            if (!state.ApplySubstitution(save.TeamId, outPlayer.Id, inPlayer.Id))
                throw new Exception("测试换人失败");
            MatchResultData result = state.FinishMatch();
            if (!result.HomeStarted.Contains(outPlayer.Id) || result.HomeStarted.Contains(inPlayer.Id))
                throw new Exception("首发名单没有保留开场 11 人");
            if (!result.HomeAppeared.Contains(outPlayer.Id) || !result.HomeAppeared.Contains(inPlayer.Id))
                throw new Exception("出场名单没有同时包含被换下和替补登场球员");
            if (result.HomeLineup.Contains(outPlayer.Id) || !result.HomeLineup.Contains(inPlayer.Id))
                throw new Exception("终场阵容没有反映换人");

            int outBefore, inBefore;
            save.Appearances.TryGetValue(outPlayer.Id, out outBefore);
            save.Appearances.TryGetValue(inPlayer.Id, out inBefore);
            ClubEngine.ApplyMatchLoad(save, home, result.HomeAppeared, result, home.Id, true, "2026-08-15");
            if (save.Appearances[outPlayer.Id] != outBefore + 1 || save.Appearances[inPlayer.Id] != inBefore + 1)
                throw new Exception("被换下/替补登场球员的出场数没有增加");
            log.AppendLine("appearances out=" + outBefore + "->" + save.Appearances[outPlayer.Id] +
                " in=" + inBefore + "->" + save.Appearances[inPlayer.Id] +
                " appeared=" + result.HomeAppeared.Count + " started=" + result.HomeStarted.Count);
        }

        /// <summary>全联赛关系 + 每日动态 + 董事会承诺 + 教练组信任。</summary>
        private static void TestLeagueLife(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            if (save.BoardPromises.Count < 2) throw new Exception("董事会承诺清单没有初始化");
            if (save.Factions.Count < 2) throw new Exception("更衣室派系没有初始化");
            if (save.CoachTrust != 55) throw new Exception("教练组信任初始值异常：" + save.CoachTrust);

            int guard = 0;
            while (guard++ < 6 && !Career.SeasonComplete(save))
            {
                Fixture fixture = Career.NextUserFixture(save);
                if (fixture == null) break;
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
                MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                    home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed),
                    away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17), seed,
                    home.Id == save.TeamId ? save.Lineup : null,
                    away.Id == save.TeamId ? save.Lineup : null);
                Career.SimulateRound(world, save, result, fixture);
            }
            if (save.DayEvents.Count == 0) throw new Exception("没有生成每日动态");
            int days = save.DayEvents.Select(e => e.Date).Distinct().Count();
            int multiDays = save.DayEvents.GroupBy(e => e.Date).Count(g => g.Count() >= 2);
            int optionEvents = save.DayEvents.Count(e => e.Options.Count > 0);
            string minDate = save.DayEvents.Min(e => e.Date);
            string maxDate = save.DayEvents.Max(e => e.Date);
            log.AppendLine("dayEvents=" + save.DayEvents.Count + " days=" + days + " multiEventDays=" + multiDays +
                " optionEvents=" + optionEvents + " range=" + minDate + ".." + maxDate + " cursor=" + save.EventCursor +
                " round=" + save.CurrentRound);
            if (optionEvents == 0) throw new Exception("每日动态里没有可处理的选项");

            DayEvent chosen = save.DayEvents.FirstOrDefault(e => !e.Resolved && e.Options.Count > 0);
            if (chosen == null) throw new Exception("找不到未处理的动态事件");
            string reply = DailyEvents.Resolve(world, save, chosen, chosen.Options[0].Key);
            if (!chosen.Resolved || string.IsNullOrEmpty(chosen.Chosen)) throw new Exception("动态事件处理失败：" + reply);

            // 承诺下一轮取胜：赢了就兑现
            BoardPromise promise = LeagueLife.AddNextWinPromise(save);
            save.CurrentRound = promise.DueRound;
            save.Results.Insert(0, new ResultRecord
            {
                Round = promise.DueRound, OpponentId = "barcelona", Home = true, GoalsFor = 3, GoalsAgainst = 0
            });
            int confidenceBefore = save.Confidence;
            LeagueLife.Weekly(world, save);
            if (promise.Status != "kept") throw new Exception("承诺兑现判定异常：" + promise.Status);
            if (save.Confidence <= confidenceBefore) throw new Exception("兑现承诺后董事会信心没有上升");
            log.AppendLine("boardPromise=" + promise.Status + " confidence=" + confidenceBefore + "->" + save.Confidence);

            // 教练组信任影响分析组准确率
            save.CoachTrust = 80;
            double high = LeagueLife.ScoutAccuracy(save);
            save.CoachTrust = 20;
            double low = LeagueLife.ScoutAccuracy(save);
            log.AppendLine("scoutAccuracy trust80=" + high.ToString("0.00") + " trust20=" + low.ToString("0.00"));
            if (high <= low) throw new Exception("教练组信任没有影响分析师准确率");

            // AI 队也走关系系统：一名替补连续缺阵后会进入行动阶梯
            World aiWorld = Data.LoadWorld();
            SaveGame aiSave = Career.NewCareer(aiWorld, "laliga", "real-madrid");
            Team rival = aiWorld.Team("barcelona");
            Player benchPlayer = rival.Players.OrderByDescending(p => p.Overall).Skip(15).First();
            aiSave.MissedRounds[benchPlayer.Id] = 20;
            ClubEngine.UpdatePlayingTime(aiWorld, aiSave);
            int aiLevel = Relations.LevelOf(aiSave, benchPlayer);
            log.AppendLine("aiRelations player=" + benchPlayer.Name + " level=" + aiLevel);
            if (aiLevel < 1) throw new Exception("AI 队的替补缺阵后没有产生不满");
        }

        /// <summary>场外系统报告：每日动态频率、类型分布、AI 更衣室、承诺与教练组信任。</summary>
        public static void LifeReport(string path)
        {
            StringBuilder log = new StringBuilder();
            try
            {
                World world = Data.LoadWorld();
                SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
                int guard = 0;
                while (!Career.SeasonComplete(save) && guard++ < 60)
                {
                    Fixture fixture = Career.NextUserFixture(save);
                    if (fixture == null) break;
                    Team home = world.Team(fixture.HomeId);
                    Team away = world.Team(fixture.AwayId);
                    int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
                    MatchResultData result = Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                        home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed),
                        away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17), seed,
                        home.Id == save.TeamId ? save.Lineup : null,
                        away.Id == save.TeamId ? save.Lineup : null);
                    Career.SimulateRound(world, save, result, fixture);
                }
                List<DayEvent> events = save.DayEvents;
                log.AppendLine("赛季=" + save.Season + " 积分=" + Engine.BuildTable(world, save).First(r => r.TeamId == save.TeamId).Points);
                log.AppendLine("每日动态=" + events.Count + " 条，覆盖 " + events.Select(e => e.Date).Distinct().Count() + " 个日期");
                log.AppendLine("事件分布：" + string.Join(" ", events.GroupBy(e => e.Type)
                    .OrderByDescending(g => g.Count()).Select(g => g.Key + "=" + g.Count()).ToArray()));
                log.AppendLine("同日多条的天数=" + events.GroupBy(e => e.Date).Count(g => g.Count() >= 2) +
                    " 单条天数=" + events.GroupBy(e => e.Date).Count(g => g.Count() == 1) +
                    " 最热闹一天=" + events.GroupBy(e => e.Date).OrderByDescending(g => g.Count()).First().Key +
                    "（" + events.GroupBy(e => e.Date).OrderByDescending(g => g.Count()).First().Count() + " 条）");
                log.AppendLine("可处理事件=" + events.Count(e => e.Options.Count > 0) + " 已处理=" + events.Count(e => e.Resolved));
                log.AppendLine("董事会承诺=" + save.BoardPromises.Count + "：" + string.Join("；",
                    save.BoardPromises.Select(p => p.Description + "[" + p.Status + "]").ToArray()));
                log.AppendLine("教练组信任=" + save.CoachTrust + "（" + LeagueLife.CoachTrustLabel(save) + "）");
                List<ActorState> ai = save.Actors.Values.Where(a => world.Player(a.Id) != null &&
                    world.Player(a.Id).TeamId != save.TeamId).ToList();
                log.AppendLine("AI 关系演员=" + ai.Count + "，最高等级=" + (ai.Count == 0 ? 0 : ai.Max(a => a.Level)) +
                    "，等级分布：" + string.Join(" ", ai.GroupBy(a => a.Level).OrderBy(g => g.Key)
                        .Select(g => g.Key + "=" + g.Count()).ToArray()));
                log.AppendLine("全联赛不满=" + save.Unhappy.Count + " 转会申请=" + save.TransferRequests.Count);
            }
            catch (Exception error)
            {
                log.AppendLine("ERROR " + error);
            }
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
        }
        /// <summary>进球分布诊断：看「几分钟连进几球」到底是概率波动还是引擎问题。</summary>
        public static void GoalReport(string path, int matches)
        {
            StringBuilder log = new StringBuilder();
            log.AppendLine("比赛数," + matches);
            log.AppendLine("总进球,场均,同分钟重复进球,5 分钟内≥2 球,5 分钟内≥3 球,窗口数,泊松期望≥2,泊松期望≥3");
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            int total = 0;
            int duplicateMinute = 0;
            int burst2 = 0;
            int burst3 = 0;
            int windows = 0;
            double expected2 = 0;
            double expected3 = 0;
            for (int i = 0; i < matches; i++)
            {
                Fixture fixture = save.Fixtures[i % save.Fixtures.Count];
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId) + i * 7919;
                MatchResultData result = Career.PlayQuick(world, home, away,
                    Career.AiTactics(home, seed), Career.AiTactics(away, seed + 17), seed);
                List<int> goals = result.Events.Where(e => e.Type == "goal").Select(e => e.Minute).OrderBy(m => m).ToList();
                total += goals.Count;
                for (int k = 1; k < goals.Count; k++)
                    if (goals[k] == goals[k - 1]) duplicateMinute++;

                double lambda = Math.Max(0.2, goals.Count / 18.0);
                double p2 = 1 - Math.Exp(-lambda) * (1 + lambda);
                double p3 = p2 - Math.Exp(-lambda) * lambda * lambda / 2.0;
                for (int start = 0; start < 90; start += 5)
                {
                    int count = goals.Count(m => m >= start && m < start + 5);
                    if (count >= 2) burst2++;
                    if (count >= 3) burst3++;
                    windows++;
                    expected2 += p2;
                    expected3 += p3;
                }
            }
            log.AppendLine(total + "," + (total / (double)matches).ToString("0.00") + "," + duplicateMinute + "," +
                burst2 + "," + burst3 + "," + windows + "," + expected2.ToString("0.0") + "," + expected3.ToString("0.0"));
            log.AppendLine("（同分钟重复进球 > 0 说明同一分钟结算了两次，是 bug；否则只是概率聚集）");

            // 直播路径（带暂停指挥）单独抽样，排除「指挥结算导致重复进球」。
            int liveTotal = 0, liveBurst2 = 0, liveDuplicate = 0;
            for (int i = 0; i < 100; i++)
            {
                Fixture fixture = save.Fixtures[i % save.Fixtures.Count];
                Team home = world.Team(fixture.HomeId);
                Team away = world.Team(fixture.AwayId);
                int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId) + i * 104729;
                Tactics homeTactics = Career.AiTactics(home, seed);
                Tactics awayTactics = Career.AiTactics(away, seed + 17);
                MatchState state = new MatchState(ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                    homeTactics, awayTactics,
                    ClubEngine.MatchLineup(save, home, homeTactics), ClubEngine.MatchLineup(save, away, awayTactics),
                    seed, true, save.TeamId, save.FanSupport);
                foreach (Player player in home.Players) state.Fitness[player.Id] = ClubEngine.FitnessFor(save, player);
                foreach (Player player in away.Players) state.Fitness[player.Id] = ClubEngine.FitnessFor(save, player);
                int guard = 0;
                while (!state.Finished && guard++ < 200)
                {
                    state.PlayMinutes(state.LastMinute);
                    while (state.Pending != null) state.ResolvePending(state.DefaultChoice());
                }
                List<int> goals = state.Events.Where(e => e.Type == "goal").Select(e => e.Minute).OrderBy(m => m).ToList();
                liveTotal += goals.Count;
                for (int k = 1; k < goals.Count; k++)
                    if (goals[k] == goals[k - 1]) liveDuplicate++;
                for (int start = 0; start < 90; start += 5)
                    if (goals.Count(m => m >= start && m < start + 5) >= 2) liveBurst2++;
            }
            log.AppendLine("直播 100 场：场均 " + (liveTotal / 100.0).ToString("0.00") + " 球，5 分钟内≥2 球 " +
                liveBurst2 + " 次，同分钟重复 " + liveDuplicate + " 次");
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
        }

        /// <summary>赛程诊断报告：打印五大联赛的赛历、改期数量与休息天数分布。</summary>
        public static void CalendarReport(string path)
        {
            StringBuilder log = new StringBuilder();
            string[] leagues = { "pl", "laliga", "seriea", "bundesliga", "ligue1" };
            foreach (string leagueId in leagues)
            {
                World world = Data.LoadWorld();
                List<Team> teams = world.TeamsByLeague[leagueId];
                SaveGame save = Career.NewCareer(world, leagueId, teams[0].Id);
                log.AppendLine("=== " + leagueId + " " + teams[0].Name + " ===");
                for (int round = 1; round <= Career.TotalRounds(save); round++)
                {
                    int changed = save.Fixtures.Count(f => f.Round == round && !string.IsNullOrEmpty(f.Note));
                    string note = Career.RoundNote(save, round);
                    log.AppendLine("R" + round.ToString().PadLeft(2) + " " + save.RoundDates[round - 1] + " " +
                        TextUtil.DateLong(Career.RoundDate(save, round)) + " 改期=" + changed +
                        (note.Length > 0 ? " · " + note : ""));
                }
                Dictionary<int, int> restHistogram = new Dictionary<int, int>();
                int minRest = 99;
                string minInfo = "";
                string tightTeam = "";
                Fixture tightFixture = null;
                foreach (Fixture fixture in save.Fixtures)
                {
                    foreach (string teamId in new string[] { fixture.HomeId, fixture.AwayId })
                    {
                        int rest = SeasonCalendar.RestDays(save, teamId, fixture.Date);
                        int bucket = Math.Min(rest, 7);
                        int count;
                        restHistogram.TryGetValue(bucket, out count);
                        restHistogram[bucket] = count + 1;
                        if (rest < minRest)
                        {
                            minRest = rest;
                            minInfo = "第 " + fixture.Round + " 轮 " + fixture.Date + " " + teamId;
                            tightTeam = teamId;
                            tightFixture = fixture;
                        }
                    }
                }
                if (tightFixture != null)
                {
                    log.AppendLine("最紧的一段：" + tightTeam + " 的赛程");
                    foreach (Fixture own in save.Fixtures.Where(f => f.Involves(tightTeam)).OrderBy(f => f.Date)
                        .Where(f => string.CompareOrdinal(f.Date, tightFixture.Date) <= 0).Reverse().Take(3).Reverse())
                        log.AppendLine("  " + own.Date + " 第 " + own.Round + " 轮 " + own.HomeId + " vs " + own.AwayId +
                            (string.IsNullOrEmpty(own.Note) ? "" : " · " + own.Note));
                    foreach (Fixture own in SeasonCalendar.AllFixtures(save)
                        .Where(f => f != tightFixture && f.Involves(tightTeam) && !save.Fixtures.Contains(f))
                        .Where(f => string.CompareOrdinal(f.Date, tightFixture.Date) < 0).OrderBy(f => f.Date).Reverse().Take(2))
                        log.AppendLine("  其他赛事：" + own.Date + " " + own.HomeId + " vs " + own.AwayId);
                }
                log.AppendLine("改期总数=" + save.Fixtures.Count(f => !string.IsNullOrEmpty(f.Note)) +
                    " 最少休息=" + minRest + "（" + minInfo + "）");
                foreach (KeyValuePair<int, int> pair in restHistogram.OrderBy(p => p.Key))
                    log.AppendLine("  休息 " + pair.Key + " 天：" + pair.Value + " 场");
                log.AppendLine("杯赛首轮=" + (save.Cup.Replays != null ? "重赛机制已启用" : "-") +
                    " 欧冠场次=" + save.Europe.Fixtures.Count);
                log.AppendLine("");
            }
            File.WriteAllText(path, log.ToString(), Encoding.UTF8);
        }

        private static void TestAccounts(string outputDir, StringBuilder log)
        {
            AccountStore.Root = Path.Combine(outputDir, "accounts");
            string error;
            Account registered = AccountStore.Register("测试主帅", "1234", out error);
            if (registered == null) throw new Exception("注册失败：" + error);
            Account loggedIn = AccountStore.Login("测试主帅", "1234", out error);
            if (loggedIn == null) throw new Exception("登录失败：" + error);
            if (AccountStore.Login("测试主帅", "bad", out error) != null) throw new Exception("错误密码不应登录成功");

            string accountFile = Path.Combine(AccountStore.Root, "accounts.json");
            if (!File.Exists(accountFile + ".bak")) throw new Exception("账号保存没有生成 .bak 备份");
            File.WriteAllText(accountFile, "{ broken", Encoding.UTF8);
            Account fallback = AccountStore.Login("测试主帅", "1234", out error);
            if (fallback == null) throw new Exception("账号主文件损坏时没有回退备份：" + error);
            string invalidSalt = "[{\"Username\":\"坏盐\",\"Salt\":\"@@@\",\"Hash\":\"x\"}]";
            File.Delete(accountFile + ".bak");
            File.WriteAllText(accountFile, invalidSalt, Encoding.UTF8);
            if (AccountStore.Login("坏盐", "1234", out error) != null || string.IsNullOrEmpty(error))
                throw new Exception("损坏的 Salt 没有给出明确错误");
            File.WriteAllText(accountFile, "{ broken", Encoding.UTF8);
            File.WriteAllText(accountFile + ".bak", "{ broken", Encoding.UTF8);
            if (AccountStore.Login("测试主帅", "1234", out error) != null)
                throw new Exception("主账号和备份都损坏时不应登录成功");
            if (AccountStore.Register("另一个", "1234", out error) != null)
                throw new Exception("账号文件损坏时注册不应覆盖文件");
            try { File.Delete(accountFile); } catch { }
            try { File.Delete(accountFile + ".bak"); } catch { }
            if (AccountStore.Register("测试主帅", "1234", out error) == null)
                throw new Exception("修复账号文件后无法重新注册：" + error);
            log.AppendLine("account=" + loggedIn.Username + " backupFallback=ok invalidSalt=ok corrupt=protected");
        }

        private static void TestAppSettings(string outputDir, StringBuilder log)
        {
            int original = AppSettings.ScaleIndex;
            int originalMode = AppSettings.DataMode;
            string originalCustom = AppSettings.CustomDataRoot;
            string originalLast = AppSettings.LastDataRoot;
            bool originalFallbackActive = AppSettings.FallbackActive;
            string originalFallbackTarget = AppSettings.FallbackTarget;
            string originalFallbackMessage = AppSettings.FallbackMessage;
            string path = Path.Combine(outputDir, "settings-test.json");
            AppSettings.SetScaleIndex(3);
            AppSettings.DataMode = DataLocation.Custom;
            AppSettings.CustomDataRoot = Path.Combine(outputDir, "custom-root");
            AppSettings.LastDataRoot = Path.Combine(outputDir, "last-root");
            AppSettings.FallbackActive = true;
            AppSettings.FallbackTarget = Path.Combine(outputDir, "fallback-target");
            AppSettings.FallbackMessage = "回退原因测试";
            AppSettings.SaveTo(path);
            AppSettings.SetScaleIndex(1);
            AppSettings.ResetDataLocationPreference();
            AppSettings.LoadFrom(path);
            if (AppSettings.ScaleIndex != 3) throw new Exception("界面缩放设置没有保存/读取");
            if (AppSettings.DataMode != DataLocation.Custom) throw new Exception("数据位置模式没有保存/读取");
            if (AppSettings.CustomDataRoot != Path.Combine(outputDir, "custom-root")) throw new Exception("自定义目录没有保存/读取");
            if (AppSettings.LastDataRoot != Path.Combine(outputDir, "last-root")) throw new Exception("上次数据目录没有保存/读取");
            if (!AppSettings.FallbackActive || AppSettings.FallbackMessage != "回退原因测试" ||
                AppSettings.FallbackTarget != Path.Combine(outputDir, "fallback-target"))
                throw new Exception("数据目录回退状态没有持久化");
            if (Math.Abs(AppSettings.UiScale - 1.2) > 0.001) throw new Exception("界面缩放倍率异常");
            File.WriteAllText(path, "{ bad json", Encoding.UTF8);
            AppSettings.SetScaleIndex(2);
            AppSettings.LoadFrom(path);
            if (AppSettings.ScaleIndex != 1) throw new Exception("损坏的设置文件应回退到标准缩放");
            if (AppSettings.DataMode != DataLocation.Auto) throw new Exception("损坏的设置文件应回退到自动数据位置");
            AppSettings.SetScaleIndex(99);
            if (AppSettings.ScaleIndex != 3) throw new Exception("界面缩放档位没有限制在范围内");
            File.WriteAllText(path, "{\"UiScaleIndex\":1,\"DataMode\":99}", Encoding.UTF8);
            AppSettings.LoadFrom(path);
            if (AppSettings.DataMode != DataLocation.Auto) throw new Exception("数据位置模式没有限制在范围内");
            AppSettings.SetScaleIndex(original);
            AppSettings.DataMode = originalMode;
            AppSettings.CustomDataRoot = originalCustom;
            AppSettings.LastDataRoot = originalLast;
            AppSettings.FallbackActive = originalFallbackActive;
            AppSettings.FallbackTarget = originalFallbackTarget;
            AppSettings.FallbackMessage = originalFallbackMessage;
            log.AppendLine("settings=persist/fallback ok");
        }

        private static void TestDataLocation(string outputDir, StringBuilder log)
        {
            string baseDir = Path.Combine(outputDir, "data-location");
            string userRoot = Path.Combine(baseDir, "user");
            string programRoot = Path.Combine(baseDir, "program");
            string customRoot = Path.Combine(baseDir, "custom");
            Directory.CreateDirectory(baseDir);

            int active;
            bool fallback;
            string reason;
            string resolved = DataLocation.ResolveRoot(DataLocation.Auto, "", userRoot, programRoot, false,
                out active, out fallback, out reason);
            if (resolved != userRoot || active != DataLocation.User || fallback)
                throw new Exception("自动模式没有回退到用户目录");
            resolved = DataLocation.ResolveRoot(DataLocation.Auto, "", userRoot, programRoot, true,
                out active, out fallback, out reason);
            if (resolved != programRoot || active != DataLocation.Program || fallback)
                throw new Exception("便携模式没有选择程序目录");
            resolved = DataLocation.ResolveRoot(DataLocation.User, "", userRoot, programRoot, true,
                out active, out fallback, out reason);
            if (resolved != userRoot || active != DataLocation.User)
                throw new Exception("显式用户目录没有覆盖便携自动检测");
            resolved = DataLocation.ResolveRoot(DataLocation.Custom, "", userRoot, programRoot, false,
                out active, out fallback, out reason);
            if (!fallback || resolved != userRoot || active != DataLocation.User || string.IsNullOrEmpty(reason))
                throw new Exception("空的自定义目录没有回退到用户目录");
            resolved = DataLocation.ResolveRoot(DataLocation.Custom, customRoot, userRoot, programRoot, false,
                out active, out fallback, out reason);
            if (fallback || resolved != customRoot || active != DataLocation.Custom)
                throw new Exception("自定义目录解析失败 fallback=" + fallback + " active=" + active +
                    " resolved=" + resolved + " custom=" + customRoot + " reason=" + reason);

            string notWritable = Path.Combine(baseDir, "not-a-folder");
            File.WriteAllText(notWritable, "x");
            resolved = DataLocation.ResolveRoot(DataLocation.Program, "", userRoot, notWritable, false,
                out active, out fallback, out reason);
            if (!fallback || resolved != userRoot || active != DataLocation.User || string.IsNullOrEmpty(reason))
                throw new Exception("不可写的程序目录没有回退到用户目录");

            string source = Path.Combine(baseDir, "source");
            string target = Path.Combine(baseDir, "target");
            Directory.CreateDirectory(Path.Combine(source, "users", "abc123"));
            File.WriteAllText(Path.Combine(source, "accounts.json"), "{\"accounts\":1}");
            File.WriteAllText(Path.Combine(source, "career.json"), "{\"legacy\":1}");
            File.WriteAllText(Path.Combine(source, "settings.json"), "{\"uiScaleIndex\":3}");
            File.WriteAllText(Path.Combine(source, "users", "abc123", "career.json"), "{\"save\":1}");
            string error;
            if (!DataLocation.CopyData(source, target, out error))
                throw new Exception("账号/存档复制失败：" + error);
            if (!File.Exists(Path.Combine(target, "accounts.json"))) throw new Exception("账号列表没有复制");
            if (!File.Exists(Path.Combine(target, "career.json"))) throw new Exception("旧版游客存档没有复制");
            if (!File.Exists(Path.Combine(target, "users", "abc123", "career.json"))) throw new Exception("账号存档没有复制");
            if (File.Exists(Path.Combine(target, "settings.json"))) throw new Exception("设置文件不应随数据一起复制");
            if (!DataLocation.HasData(target)) throw new Exception("复制后目标目录没有被识别为有数据");

            // 目标已有数据时迁移必须先备份，再覆盖。
            string target2 = Path.Combine(baseDir, "target2");
            Directory.CreateDirectory(target2);
            File.WriteAllText(Path.Combine(target2, "accounts.json"), "{\"accounts\":\"old\"}");
            string backup;
            if (!DataLocation.MigrateData(source, target2, out backup, out error))
                throw new Exception("带备份的迁移失败：" + error);
            if (string.IsNullOrEmpty(backup) || !Directory.Exists(backup))
                throw new Exception("目标已有数据时没有生成备份");
            if (File.ReadAllText(Path.Combine(backup, "accounts.json")) != "{\"accounts\":\"old\"}")
                throw new Exception("迁移备份内容不正确");
            if (File.ReadAllText(Path.Combine(target2, "accounts.json")) != "{\"accounts\":1}")
                throw new Exception("迁移后目标数据没有更新");

            // 首次启用便携模式：空的 saves 目录应从用户目录自动得到账号和存档。
            string autoUser = Path.Combine(baseDir, "auto-user");
            string autoProgram = Path.Combine(baseDir, "auto-program");
            Directory.CreateDirectory(Path.Combine(autoUser, "users", "u1"));
            File.WriteAllText(Path.Combine(autoUser, "accounts.json"), "{\"src\":\"user\"}");
            File.WriteAllText(Path.Combine(autoUser, "users", "u1", "career.json"), "{\"save\":1}");
            string autoTarget = DataLocation.PrepareRoot(DataLocation.Auto, "", autoUser, autoProgram, true, "",
                out active, out fallback, out reason);
            if (autoTarget != autoProgram || active != DataLocation.Program || fallback)
                throw new Exception("首次便携启用没有选中程序目录");
            if (!File.Exists(Path.Combine(autoProgram, "accounts.json")) ||
                !File.Exists(Path.Combine(autoProgram, "users", "u1", "career.json")))
                throw new Exception("首次启用便携模式没有复制已有账号和存档");

            // 如果便携目录已经有自己的数据，则不能用用户目录自动覆盖。
            string occupiedProgram = Path.Combine(baseDir, "occupied-program");
            Directory.CreateDirectory(occupiedProgram);
            File.WriteAllText(Path.Combine(occupiedProgram, "accounts.json"), "{\"src\":\"portable\"}");
            autoTarget = DataLocation.PrepareRoot(DataLocation.Auto, "", autoUser, occupiedProgram, true, autoUser,
                out active, out fallback, out reason);
            if (autoTarget != occupiedProgram || active != DataLocation.Program)
                throw new Exception("已有的便携数据目录没有被采用");
            if (File.ReadAllText(Path.Combine(occupiedProgram, "accounts.json")) != "{\"src\":\"portable\"}")
                throw new Exception("已有的便携数据被用户目录覆盖");

            // 设置页的迁移按钮走 ApplyMode：复制数据、写设置、切换当前存储根目录和账号目录。
            string applySource = Path.Combine(baseDir, "apply-source");
            string applyTarget = Path.Combine(baseDir, "apply-target");
            Directory.CreateDirectory(Path.Combine(applySource, "users", "u9"));
            File.WriteAllText(Path.Combine(applySource, "accounts.json"), "{\"apply\":1}");
            File.WriteAllText(Path.Combine(applySource, "users", "u9", "career.json"), "{\"save\":9}");

            string oldBase = Storage.BaseRoot;
            string oldRoot = Storage.Root;
            string oldUser = Storage.CurrentUser;
            string oldAccountRoot = AccountStore.Root;
            string oldSettingsFile = AppSettings.FilePath;
            int oldMode = AppSettings.DataMode;
            string oldCustom = AppSettings.CustomDataRoot;
            string oldLast = AppSettings.LastDataRoot;
            bool oldFallbackActive = AppSettings.FallbackActive;
            string oldFallbackTarget = AppSettings.FallbackTarget;
            string oldFallbackMessage = AppSettings.FallbackMessage;
            int oldActiveMode = DataLocation.ActiveMode;
            string oldFallback = DataLocation.FallbackReason;
            bool oldPortable = DataLocation.PortableDetected;
            try
            {
                Storage.BaseRoot = applySource;
                Storage.Root = applySource;
                Storage.CurrentUser = "游客";
                AccountStore.Root = applySource;
                AppSettings.FilePath = Path.Combine(baseDir, "apply-settings.json");
                AppSettings.DataMode = DataLocation.Auto;
                AppSettings.CustomDataRoot = "";
                AppSettings.LastDataRoot = "";
                AppSettings.FallbackActive = true;
                AppSettings.FallbackTarget = "old-target";
                AppSettings.FallbackMessage = "old-reason";
                string message;
                if (!DataLocation.ApplyMode(DataLocation.Custom, applyTarget, out message))
                    throw new Exception("设置页迁移失败：" + message);
                if (!DataLocation.SamePath(Storage.BaseRoot, applyTarget)) throw new Exception("迁移后数据根目录没有切换");
                if (!DataLocation.SamePath(Storage.Root, applyTarget)) throw new Exception("迁移后当前存档目录没有切换");
                if (!DataLocation.SamePath(AccountStore.Root, applyTarget)) throw new Exception("迁移后账号目录没有切换");
                if (!File.Exists(Path.Combine(applyTarget, "accounts.json")) ||
                    !File.Exists(Path.Combine(applyTarget, "users", "u9", "career.json")))
                    throw new Exception("迁移后目标目录缺少账号或存档");
                if (AppSettings.DataMode != DataLocation.Custom ||
                    !DataLocation.SamePath(AppSettings.CustomDataRoot, applyTarget) ||
                    !DataLocation.SamePath(AppSettings.LastDataRoot, applyTarget))
                    throw new Exception("迁移后数据位置设置没有保存");
                if (AppSettings.FallbackActive || !string.IsNullOrEmpty(AppSettings.FallbackMessage))
                    throw new Exception("手动迁移后没有清除数据目录回退状态");
                if (!File.Exists(Path.Combine(baseDir, "apply-settings.json")))
                    throw new Exception("迁移后设置文件没有写入");
            }
            finally
            {
                Storage.BaseRoot = oldBase;
                Storage.Root = oldRoot;
                Storage.CurrentUser = oldUser;
                AccountStore.Root = oldAccountRoot;
                AppSettings.FilePath = oldSettingsFile;
                AppSettings.DataMode = oldMode;
                AppSettings.CustomDataRoot = oldCustom;
                AppSettings.LastDataRoot = oldLast;
                AppSettings.FallbackActive = oldFallbackActive;
                AppSettings.FallbackTarget = oldFallbackTarget;
                AppSettings.FallbackMessage = oldFallbackMessage;
                DataLocation.ActiveMode = oldActiveMode;
                DataLocation.FallbackReason = oldFallback;
                DataLocation.PortableDetected = oldPortable;
            }
            log.AppendLine("dataLocation=resolve/copy/backup/auto/apply ok");
        }

        private static void TestClubSystems(World world, string outputDir, StringBuilder log)
        {
            Storage.Root = Path.Combine(outputDir, "storage-systems");
            Directory.CreateDirectory(Storage.Root);
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team user = world.Team(save.TeamId);
            if (save.Contracts.Count < 2000) throw new Exception("合同初始化失败");
            if (save.Youth.Count != 3) throw new Exception("青训初始人数异常");
            if (save.WageBudget <= 0) throw new Exception("工资帽初始化失败");
            log.AppendLine("contracts=" + save.Contracts.Count);

            // 合同：真实数据必须命中，估算值必须合理（老将一年一签，年轻人 2-5 年）。
            Player vinicius = world.Team("real-madrid").Players.FirstOrDefault(p => p.Id == "real-madrid:18");
            if (vinicius == null || vinicius.Contract != 2032)
                throw new Exception("真实合同数据没有生效：" + (vinicius != null ? vinicius.Contract : -1));
            int realContracts = 0;
            int generated = 0;
            foreach (Team club in world.Teams)
            {
                foreach (Player player in club.Players)
                {
                    int years = ClubEngine.ContractEnd(save, player) - save.Season;
                    if (ClubEngine.HasRealContract(player)) { realContracts++; continue; }
                    generated++;
                    if (years < 1 || years > 5) throw new Exception("估算合同年限异常：" + player.Name + " " + years);
                    if (player.Age >= 34 && years > 2)
                        throw new Exception("老将合同太长：" + player.Name + " " + player.Age + " 岁 " + years + " 年");
                }
            }
            log.AppendLine("realContracts=" + realContracts + " generatedContracts=" + generated);
            if (realContracts < 10) throw new Exception("真实合同数据太少：" + realContracts);
            log.AppendLine("youth=" + save.Youth.Count + " level=" + save.YouthLevel);
            log.AppendLine("wageBudget=" + save.WageBudget);

            Player target = null;
            double targetAsk = 0;
            foreach (Team club in world.Teams)
            {
                if (club.Id == save.TeamId) continue;
                foreach (Player player in club.Players)
                {
                    bool blocked;
                    double ask = ClubEngine.AskingFor(world, save, player, out blocked);
                    if (blocked) continue;
                    if (ClubEngine.InterestOf(player, user.Strength) == "refuse") continue;
                    if (ask > save.Budget) continue;
                    if (ClubEngine.WageBill(user, save) + ClubEngine.PlayerWage(player) > save.WageBudget) continue;
                    target = player;
                    targetAsk = ask;
                    break;
                }
                if (target != null) break;
            }
            if (target == null) throw new Exception("找不到可测试的转会目标");
            ClubEngine.OfferOutcome offer = ClubEngine.MakeOffer(world, save, target, targetAsk);
            if (offer.Status != "accept") throw new Exception("按要价转会没有成交：" + offer.Message);
            if (!user.Players.Any(p => p.Id == target.Id)) throw new Exception("转会目标没有进入阵容");
            log.AppendLine("transfer=" + target.Name + " fee=" + offer.Price);

            string renewal = ClubEngine.RenewContract(world, save, user.Players.OrderByDescending(p => p.Overall).First());
            if (string.IsNullOrEmpty(renewal)) throw new Exception("续约没有返回结果");
            log.AppendLine("renew=" + renewal);

            Player sold = user.Players.Where(p => p.Id != target.Id).OrderBy(p => p.Overall).First();
            string sale = ClubEngine.SellPlayer(world, save, sold);
            log.AppendLine("sale=" + sale);

            Player loanTarget = null;
            foreach (Team club in world.Teams)
            {
                if (club.Id == save.TeamId) continue;
                foreach (Player player in club.Players)
                {
                    if (!ClubEngine.CanLoan(player)) continue;
                    if (ClubEngine.InterestOf(player, user.Strength) == "refuse") continue;
                    bool blocked;
                    ClubEngine.AskingFor(world, save, player, out blocked);
                    if (blocked) continue;
                    if (ClubEngine.WageBill(user, save) + ClubEngine.PlayerWage(player) * 0.5 > save.WageBudget) continue;
                    loanTarget = player;
                    break;
                }
                if (loanTarget != null) break;
            }
            if (loanTarget == null) throw new Exception("找不到可测试的租借目标");
            double loanFee = ClubEngine.RequiredLoanFee(loanTarget, 0.5);
            ClubEngine.LoanOutcome loan = ClubEngine.MakeLoanOffer(world, save, loanTarget, loanFee, 0.5);
            if (loan.Status != "accept") throw new Exception("租借没有成交：" + loan.Message);
            if (!user.Players.Any(p => p.Id == loanTarget.Id)) throw new Exception("租借球员没有进入阵容");
            log.AppendLine("loan=" + loanTarget.Name + " fee=" + loan.Fee);
            Storage.Save(save);
            SaveGame loanReload = Storage.Load();
            if (loanReload == null || loanReload.Loans.Count != 1) throw new Exception("租借记录没有持久化");
            World loanWorld = Data.LoadWorld();
            ClubEngine.ApplyWorld(loanWorld, loanReload);
            if (!loanWorld.Team(save.TeamId).Players.Any(p => p.Id == loanTarget.Id))
                throw new Exception("重载后租借球员丢失");
            ClubEngine.ProcessLoans(world, save);
            if (save.Loans.Count != 0) throw new Exception("租借归队失败");
            if (user.Players.Any(p => p.Id == loanTarget.Id)) throw new Exception("租借球员没有返回母队");

            SaleOffer saleOffer = ClubEngine.CreateSaleOffer(world, save, user.Players.Where(p => p.Id != target.Id && p.Overall < 86).OrderByDescending(p => p.Overall).First());
            if (saleOffer == null) throw new Exception("没有生成出售报价");
            string saleResult = ClubEngine.AcceptSale(world, save, saleOffer);
            if (!saleResult.StartsWith("已出售")) throw new Exception("出售报价没有完成");
            log.AppendLine("saleOffer=" + saleResult);

            Player youth = save.Youth.First();
            string promote = ClubEngine.PromoteYouth(world, save, youth);
            if (save.Youth.Any(p => p.Id == youth.Id)) throw new Exception("青训提拔失败：" + promote);
            log.AppendLine("promote=" + promote);

            int fansBefore = save.FanSupport;
            ClubEngine.HoldFanDay(world, save);
            if (save.FanSupport != Math.Min(100, fansBefore + 5)) throw new Exception("球迷开放日没有生效");
            log.AppendLine("fans=" + save.FanSupport);

            int budgetBefore = save.Budget;
            int wageBefore = save.WageBudget;
            string shift = ClubEngine.ShiftBudget(world, save, 10);
            if (save.Budget != budgetBefore - 10 || save.WageBudget != wageBefore + 10)
                throw new Exception("预算分配到工资帽失败：" + shift);
            string shiftBack = ClubEngine.ShiftBudget(world, save, -10);
            if (save.Budget != budgetBefore || save.WageBudget != wageBefore)
                throw new Exception("工资帽调回转会预算失败：" + shiftBack);
            log.AppendLine("budgetShift=ok");

            save.FormResults.Insert(0, new ResultRecord { Round = 1, OpponentId = "barcelona", Home = true, GoalsFor = 2, GoalsAgainst = 0, Competition = "联赛", Stage = "第 1 轮", Outcome = "W" });
            save.FormResults.Insert(0, new ResultRecord { Round = 2, OpponentId = "atletico", Home = false, GoalsFor = 2, GoalsAgainst = 1, Competition = "联赛", Stage = "第 2 轮", Outcome = "W" });
            save.FormResults.Insert(0, new ResultRecord { Round = 3, OpponentId = "sevilla", Home = true, GoalsFor = 3, GoalsAgainst = 0, Competition = "欧冠", Stage = "联赛阶段第 1 轮", Outcome = "W" });
            ClubEngine.MaybeSponsorOffer(world, save);
            if (save.SponsorOffers.Count == 0) throw new Exception("三连胜没有触发赞助报价");
            string sponsor = ClubEngine.AcceptSponsor(save, save.SponsorOffers[0].Id);
            if (save.Sponsor == null) throw new Exception("赞助合同没有签下：" + sponsor);
            log.AppendLine("sponsor=" + sponsor);

            string boardReply = ClubEngine.BoardAction(world, save, "budget");
            if (string.IsNullOrEmpty(boardReply)) throw new Exception("董事会沟通没有回应");
            string playerReply = ClubEngine.PlayerAction(world, save, target, "praise");
            if (string.IsNullOrEmpty(playerReply)) throw new Exception("球员沟通没有回应");
            log.AppendLine("board=" + boardReply);
            log.AppendLine("playerTalk=" + playerReply);

            ClubEngine.EnsureScoutCandidates(save);
            Scout scout = save.ScoutCandidates.First();
            string hire = ClubEngine.HireScout(save, scout.Id);
            if (!hire.StartsWith("已雇佣")) throw new Exception("球探雇佣失败：" + hire);
            string assign = ClubEngine.AssignScout(save, scout.Id, "brazil");
            if (string.IsNullOrEmpty(assign)) throw new Exception("球探派遣失败");
            for (int i = 0; i < 3; i++) ClubEngine.AdvanceScouts(save);
            if (save.ScoutProspects.Count == 0) throw new Exception("球探没有带回苗子");
            Player prospect = save.ScoutProspects.First();
            string prospectSign = ClubEngine.SignProspect(save, prospect.Id);
            if (!prospectSign.StartsWith("已把")) throw new Exception("球探苗子签入失败");
            if (!prospect.Name.Any(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')))
                throw new Exception("球探苗子姓名没有使用全球姓名池");
            log.AppendLine("scout=" + scout.Name + " prospect=" + prospect.Name);

            Storage.Save(save);
            SaveGame reloaded = Storage.Load();
            if (reloaded == null) throw new Exception("经营存档读取失败");
            World reloadedWorld = Data.LoadWorld();
            ClubEngine.ApplyWorld(reloadedWorld, reloaded);
            Team reloadedUser = reloadedWorld.Team(reloaded.TeamId);
            if (!reloadedUser.Players.Any(p => p.Id == target.Id))
                throw new Exception("重载后转会球员丢失");
            if (!reloadedUser.Players.Any(p => p.Id == youth.Id))
                throw new Exception("重载后青训球员丢失");
            log.AppendLine("reloadSquad=" + reloadedUser.Players.Count);

            // 旧存档迁移：v1 的随机合同要被清掉，按真实数据/新模型重算。
            SaveGame legacy = Career.NewCareer(Data.LoadWorld(), "laliga", "atletico");
            legacy.Version = 1;
            legacy.Contracts.Clear();
            legacy.Contracts["legacy:test"] = 2099;
            Player legacyInjured = world.Team("atletico").Players[0];
            legacy.Injuries[legacyInjured.Id] = 2;
            legacy.InjuryStart.Clear();
            legacy.InjuryUntil.Clear();
            legacy.FormResults.Clear();
            legacy.CurrentDate = "";
            legacy.Results.Insert(0, new ResultRecord { Round = 1, OpponentId = "real-madrid", Home = true, GoalsFor = 1, GoalsAgainst = 0 });
            Storage.Save(legacy);
            SaveGame migrated = Storage.Load();
            if (migrated == null) throw new Exception("旧存档读取失败");
            if (migrated.Version != 5) throw new Exception("存档版本没有升级：" + migrated.Version);
            if (migrated.Contracts.ContainsKey("legacy:test")) throw new Exception("旧合同没有被清理");
            if (migrated.Injuries.Count != 0) throw new Exception("旧伤病轮次没有迁移并清空");
            if (!migrated.InjuryUntil.ContainsKey(legacyInjured.Id)) throw new Exception("旧伤病没有迁移为真实日期");
            if (migrated.FormResults.Count == 0 || migrated.FormResults[0].Competition != "联赛" ||
                migrated.FormResults[0].Outcome != "W")
                throw new Exception("旧联赛战绩没有迁移到跨赛事战绩链");
            if (string.IsNullOrEmpty(migrated.CurrentDate)) throw new Exception("旧档没有初始化当前日期");
            log.AppendLine("contractMigration=ok injuryDateMigration=ok formMigration=ok");

            string oldBase = Storage.BaseRoot;
            Storage.BaseRoot = Path.Combine(outputDir, "storage-users");
            Storage.SetAccount("测试主帅");
            Storage.Save(save);
            if (!File.Exists(Path.Combine(Storage.Root, "career.json"))) throw new Exception("账号存档目录写入失败");
            Storage.BaseRoot = oldBase;
            Storage.Root = Path.Combine(outputDir, "storage");
            Directory.CreateDirectory(Storage.Root);
        }

        /// <summary>主档损坏回退备份；新档写完才轮转备份；槽位备份和删除也要完整。</summary>
        private static void TestStorageResilience(World world, string outputDir, StringBuilder log)
        {
            string oldRoot = Storage.Root;
            string root = Path.Combine(outputDir, "storage-resilience");
            try
            {
                Storage.Root = root;
                Directory.CreateDirectory(root);
                SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
                save.Confidence = 61;
                Storage.Save(save);
                save.Confidence = 62;
                Storage.Save(save);
                string main = Path.Combine(root, "career.json");
                string backup = Path.Combine(root, "career.backup.json");
                if (!File.Exists(main) || !File.Exists(backup)) throw new Exception("存档没有生成主档和备份");
                File.WriteAllText(main, "{ broken", Encoding.UTF8);
                SaveGame fallback = Storage.Load();
                if (fallback == null || fallback.Confidence != 61)
                    throw new Exception("主档损坏时没有回退到 backups");
                fallback.Confidence = 63;
                Storage.Save(fallback);
                SaveGame reloaded = Storage.Load();
                if (reloaded == null || reloaded.Confidence != 63)
                    throw new Exception("从备份恢复后无法正常保存");
                File.WriteAllText(main, "{ broken", Encoding.UTF8);
                SaveGame fallbackAgain = Storage.Load();
                if (fallbackAgain == null || fallbackAgain.Confidence != 61)
                    throw new Exception("保存时用损坏主档覆盖了唯一备份");

                save.Confidence = 70;
                Storage.SaveSlot(save, 1);
                save.Confidence = 71;
                Storage.SaveSlot(save, 1);
                string slot = Storage.SlotPath(1);
                if (!File.Exists(slot + ".backup")) throw new Exception("槽位没有生成备份");
                File.WriteAllText(slot, "{ broken", Encoding.UTF8);
                SaveGame slotFallback = Storage.LoadSlot(1);
                if (slotFallback == null || slotFallback.Confidence != 70)
                    throw new Exception("槽位主档损坏时没有回退备份");
                Storage.DeleteSlot(1);
                if (File.Exists(slot) || File.Exists(slot + ".backup"))
                    throw new Exception("删除槽位时没有同时清理备份");
                log.AppendLine("storage=saveFallback/backupProtect/slotFallback/deleteOk");
            }
            finally
            {
                Storage.Root = oldRoot;
            }
        }

        /// <summary>租入球员不能卖/续约；旧 AI 转会记录不能覆盖玩家后续交易。</summary>
        private static void TestTransferIntegrity(World world, StringBuilder log)
        {
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team user = world.Team(save.TeamId);
            Player target = null;
            foreach (Team club in world.Teams)
            {
                if (club.Id == save.TeamId) continue;
                foreach (Player player in club.Players)
                {
                    if (!ClubEngine.CanLoan(player) || ClubEngine.InterestOf(player, user.Strength) == "refuse") continue;
                    bool blocked;
                    ClubEngine.AskingFor(world, save, player, out blocked);
                    if (blocked) continue;
                    if (ClubEngine.PlayerWage(save, player) * 0.5 + ClubEngine.WageBill(user, save) > save.WageBudget) continue;
                    target = player;
                    break;
                }
                if (target != null) break;
            }
            if (target == null) throw new Exception("找不到租借测试目标");
            double fee = ClubEngine.RequiredLoanFee(target, 0.5);
            ClubEngine.LoanOutcome loan = ClubEngine.MakeLoanOffer(world, save, target, fee, 0.5);
            if (loan.Status != "accept") throw new Exception("租借测试失败：" + loan.Message);
            if (!ClubEngine.IsLoanedToUser(save, target)) throw new Exception("租入状态没有记录");
            if (ClubEngine.CreateSaleOffer(world, save, target) != null)
                throw new Exception("租入球员仍然可以生成出售报价");
            Team buyer = world.Teams.First(t => t.Id != save.TeamId && t.Id != target.TeamId);
            SaleOffer forged = new SaleOffer
            {
                PlayerId = target.Id, BuyerId = buyer.Id, Fee = 10, MaxFee = 12, Round = save.CurrentRound
            };
            if (!ClubEngine.AcceptSale(world, save, forged).Contains("租入"))
                throw new Exception("租入球员仍然能被直接出售");
            if (!ClubEngine.RenewContract(world, save, target).Contains("租入"))
                throw new Exception("租入球员仍然能续约");
            if (!ClubEngine.SellPlayer(world, save, target).Contains("租入"))
                throw new Exception("租入球员仍然能绕过报价直接出售");
            ClubEngine.ProcessLoans(world, save);
            if (ClubEngine.IsLoanedToUser(save, target)) throw new Exception("租借归队后状态没有清理");
            log.AppendLine("loanGuard target=" + target.Name + " fee=" + fee);

            // 失效的出售报价不能接受。
            Player own = world.Team(save.TeamId).Players.First(p => p.Id != target.Id);
            SaleOffer dead = new SaleOffer
            {
                PlayerId = own.Id, BuyerId = buyer.Id, Fee = 10, MaxFee = 12, Dead = true, Round = save.CurrentRound
            };
            if (!ClubEngine.AcceptSale(world, save, dead).Contains("失效"))
                throw new Exception("已失效的出售报价仍能被接受");
            log.AppendLine("deadSale=rejected");

            // 续约不能把原本更长的合同改短。
            Team ownTeam = world.Team(save.TeamId);
            save.Budget = 1000;
            save.WageBudget = Math.Max(save.WageBudget, ClubEngine.WageBill(ownTeam, save) + 200);
            bool renewed = false;
            foreach (Player candidate in ownTeam.Players.OrderBy(p => p.Overall).Take(10).ToList())
            {
                save.Contracts[candidate.Id] = save.Season + 5;
                save.PlayerMorale[candidate.Id] = 100;
                string result = ClubEngine.RenewContract(world, save, candidate,
                    ClubEngine.PlayerWage(save, candidate) * 2, 1);
                if (!result.Contains("续约")) continue;
                if (ClubEngine.ContractEnd(save, candidate) != save.Season + 5)
                    throw new Exception("续约把原合同改短：" + candidate.Name +
                        " " + ClubEngine.ContractEnd(save, candidate));
                renewed = true;
                break;
            }
            if (!renewed) throw new Exception("没有找到接受续约测试的球员");
            log.AppendLine("renewDoesNotShorten=ok");

            // 读档重放旧 AI 转会：球员已经不在原卖方时不能再次搬走。
            World replayWorld = Data.LoadWorld();
            SaveGame replay = Career.NewCareer(replayWorld, "laliga", "real-madrid");
            Player moved = replayWorld.Team("barcelona").Players.First(p => p.Age >= 20);
            Team aiBuyer = replayWorld.Team("atletico");
            Team laterBuyer = replayWorld.Team("sevilla");
            replay.AiTransfers.Add(new AiTransfer
            {
                PlayerId = moved.Id, FromId = "barcelona", ToId = aiBuyer.Id,
                Fee = 20, Season = replay.Season, Round = 0
            });
            replay.TransfersOut.Add(moved.Id);
            replay.WorldAdditions[laterBuyer.Id] = new List<Player> { moved };
            ClubEngine.ApplyWorld(replayWorld, replay);
            Player after = replayWorld.Player(moved.Id);
            if (after == null || after.TeamId != laterBuyer.Id)
                throw new Exception("旧 AI 转会重放覆盖了玩家后续交易：" +
                    (after != null ? after.TeamId : "null"));
            log.AppendLine("aiTransferReplay=ok movedTo=" + after.TeamId);
        }

        /// <summary>重复点击、读档补发和还价校验：不能刷信心/信任/青训。</summary>
        private static void TestExploitGuards(World world, StringBuilder log)
        {
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team user = world.Team(save.TeamId);
            int aiBefore = save.AiYouth.Values.Sum(v => v.Count);
            int youthBefore = save.Youth.Count;
            ClubEngine.InitializeCareer(world, save);
            if (save.AiYouth.Values.Sum(v => v.Count) != aiBefore || save.Youth.Count != youthBefore)
                throw new Exception("读档重放补发了青训球员");

            int confidence = save.Confidence;
            ClubEngine.BoardAction(world, save, "target");
            if (save.Confidence != confidence) throw new Exception("讨论目标可以反复刷董事会信心");

            Player talkTarget = user.Players.OrderBy(p => p.Overall).First();
            ClubEngine.PlayerAction(world, save, talkTarget, "praise");
            string repeat = ClubEngine.PlayerAction(world, save, talkTarget, "praise");
            if (!repeat.Contains("已经")) throw new Exception("同一轮可以重复表扬同一名球员");

            LeagueLife.AddNextWinPromise(save);
            int openBefore = save.BoardPromises.Count(p => p.Type == "next_win" && p.Status == "open");
            DayEvent dayEvent = new DayEvent
            {
                Id = "test-board-commit", Date = "2026-08-16", Round = save.CurrentRound, Type = "board",
                Title = "董事会", Body = "", Options = new List<EventOption> { new EventOption("commit", "承诺") }
            };
            DailyEvents.Resolve(world, save, dayEvent, "commit");
            int openAfter = save.BoardPromises.Count(p => p.Type == "next_win" && p.Status == "open");
            if (openAfter != openBefore)
                throw new Exception("每日动态重复创建了下一轮取胜承诺");

            // AcceptCounter 必须重新检查阵容等完整条件，不能只信旧还价。
            World guardWorld = Data.LoadWorld();
            SaveGame guard = Career.NewCareer(guardWorld, "laliga", "real-madrid");
            Team guardTeam = guardWorld.Team(guard.TeamId);
            Player candidate = null;
            foreach (Player player in guardWorld.Teams.SelectMany(t => t.Players))
            {
                if (player.TeamId == guard.TeamId) continue;
                if (ClubEngine.InterestOf(player, guardTeam.Strength) == "refuse") continue;
                candidate = player;
                break;
            }
            if (candidate == null) throw new Exception("找不到还价校验测试球员");
            guard.Negotiations[candidate.Id] = new NegotiationState
            {
                Floor = 5, Counter = 8, Rounds = 1, Dead = true, FromTeamId = candidate.TeamId
            };
            ClubEngine.OfferOutcome deadCounter = ClubEngine.AcceptCounter(guardWorld, guard, candidate, 0, 3);
            if (deadCounter.Status != "error" || !deadCounter.Message.Contains("关闭"))
                throw new Exception("已关闭的谈判还能接受还价");
            guard.Negotiations[candidate.Id].Dead = false;
            int fill = 0;
            while (guardTeam.Players.Count < ClubEngine.MaxSquad)
            {
                Player dummy = new Player();
                dummy.Id = "test-fill-" + fill++;
                dummy.Name = "测试球员" + fill;
                dummy.Position = "CM";
                dummy.Age = 25;
                dummy.Overall = 60;
                dummy.TeamId = guard.TeamId;
                dummy.Attributes = new Attributes();
                guardTeam.Players.Add(dummy);
            }
            ClubEngine.OfferOutcome fullCounter = ClubEngine.AcceptCounter(guardWorld, guard, candidate, 0, 3);
            if (fullCounter.Status != "error" || !fullCounter.Message.Contains("阵容已满"))
                throw new Exception("阵容已满时仍能接受还价：" + fullCounter.Message);
            log.AppendLine("exploitGuards targetConfidence=" + confidence +
                " repeatTalk=blocked reloadYouth=unchanged counterDead=blocked counterFull=blocked");
        }

        /// <summary>杯赛重赛：平局后必须重赛，重赛结果决定谁晋级。</summary>
        private static void TestCupReplay(StringBuilder log)
        {
            World world = Data.LoadWorld();
            Team weakest = world.TeamsByLeague["laliga"].OrderBy(t => t.Strength).First();
            SaveGame save = Career.NewCareer(world, "laliga", weakest.Id);
            if (save.Cup == null || !save.Cup.Active) throw new Exception("杯赛没有初始化");

            Fixture tie = CupEngine.UserFixture(world, save);
            if (tie == null) throw new Exception("预选轮没有找到自家签位");
            if (tie.Round != 1) throw new Exception("最弱球队应该从预选轮开始：" + tie.Round);

            MatchResultData draw = PlayCupTie(world, save, tie);
            draw.HomeGoals = 1;
            draw.AwayGoals = 1;
            CupEngine.ApplyUserResult(world, save, tie, draw);

            Fixture replay = CupEngine.ReplayFor(save, tie);
            if (replay == null) throw new Exception("平局后没有生成重赛");
            if (!replay.Replay || replay.ReplayOf < 0) throw new Exception("重赛标记异常");
            if (replay.HomeId != tie.AwayId || replay.AwayId != tie.HomeId) throw new Exception("重赛没有交换主客场");
            if (replay.Date == tie.Date) throw new Exception("重赛日期没有顺延");
            if (save.Cup.UserAlive == false) throw new Exception("平局就把用户淘汰了");
            Fixture next = CupEngine.UserFixture(world, save);
            if (next != replay)
                throw new Exception("下一场杯赛不是重赛：" + (next == null ? "null" :
                    next.HomeId + " vs " + next.AwayId + " round=" + next.Round + " replay=" + next.Replay +
                    " played=" + next.Played) + " replays=" + save.Cup.Replays.Count +
                    " stage=" + save.Cup.Stage + " alive=" + save.Cup.UserAlive);

            MatchResultData win = PlayCupTie(world, save, replay);
            win.HomeId = replay.HomeId;
            win.AwayId = replay.AwayId;
            win.HomeGoals = 2;
            win.AwayGoals = 0;
            CupEngine.ApplyUserResult(world, save, replay, win);
            if (!replay.Played) throw new Exception("重赛没有写入结果");
            if (save.Cup.Stage != 2) throw new Exception("重赛结束后没有进入 16 强：" + save.Cup.Stage);
            if (save.Cup.Fixtures.Count(f => f.Round == 2) != 8) throw new Exception("16 强对阵数量异常");
            string winner = CupEngine.TieWinner(world, save, tie);
            if (winner != replay.HomeId) throw new Exception("重赛胜者没有晋级");
            if (save.Cup.Fixtures.Where(f => f.Round == 2).All(f => !f.Involves(winner)))
                throw new Exception("晋级球队没有出现在下一轮");
            log.AppendLine("cupReplay=ok rounds=" + save.Cup.Replays.Count);
        }

        private static MatchResultData PlayCupTie(World world, SaveGame save, Fixture tie)
        {
            Team home = world.Team(tie.HomeId);
            Team away = world.Team(tie.AwayId);
            int seed = Career.SeedFor(save, tie.Round, tie.HomeId, tie.AwayId);
            Tactics homeTactics = home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed);
            Tactics awayTactics = away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17);
            return Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home), ClubEngine.PrepareTeam(save, away),
                homeTactics, awayTactics, seed,
                ClubEngine.MatchLineup(save, home, homeTactics),
                ClubEngine.MatchLineup(save, away, awayTactics));
        }

        /// <summary>
        /// 18/20 队杯赛都必须凑出完整 16 强；欧冠 36 强只能来自顶级联赛。
        /// 这两个问题曾被西甲 20 队的自测完全掩盖。
        /// </summary>
        private static void TestCompetitionStructure(StringBuilder log)
        {
            foreach (string leagueId in new string[] { "laliga", "bundesliga", "ligue1" })
            {
                World world = Data.LoadWorld();
                List<Team> teams = world.TeamsByLeague[leagueId];
                SaveGame save = Career.NewCareer(world, leagueId, teams[0].Id);
                int n = teams.Count;
                int expectedPreliminary = Math.Max(0, (n - 16) * 2);
                int expectedByes = n - expectedPreliminary;
                List<Fixture> opening = save.Cup.Fixtures.Where(f => f.Round == 1).ToList();
                int qualifiers = opening.Count * 2 + save.Cup.ByeIds.Count;
                List<string> seeded = opening.SelectMany(f => new string[] { f.HomeId, f.AwayId })
                    .Concat(save.Cup.ByeIds).ToList();
                if (opening.Count != expectedPreliminary / 2)
                    throw new Exception(leagueId + " 杯赛预选场次异常：" + opening.Count);
                if (save.Cup.ByeIds.Count != expectedByes)
                    throw new Exception(leagueId + " 杯赛轮空数异常：" + save.Cup.ByeIds.Count);
                if (qualifiers != n || seeded.Distinct().Count() != n)
                    throw new Exception(leagueId + " 杯赛参赛队重复或遗漏：" + qualifiers + "/" + seeded.Distinct().Count() + " of " + n);
                if (save.Cup.Fixtures.Any(f => f.Round == 1 && save.Cup.ByeIds.Contains(f.HomeId)))
                    throw new Exception(leagueId + " 轮空球队同时出现在预选赛");

                int guard = 0;
                while (!save.Cup.Finished && guard++ < 40)
                {
                    Fixture tie = CupEngine.UserFixture(world, save);
                    if (tie == null) break;
                    MatchResultData result = PlayCupTie(world, save, tie);
                    result.HomeGoals = 2;
                    result.AwayGoals = 0;
                    CupEngine.ApplyUserResult(world, save, tie, result);
                }
                if (!save.Cup.Finished || string.IsNullOrEmpty(save.Cup.Champion))
                    throw new Exception(leagueId + " 杯赛没有产生冠军，stage=" + save.Cup.Stage);
                List<Fixture> round2 = save.Cup.Fixtures.Where(f => f.Round == 2).ToList();
                if (round2.Count != 8) throw new Exception(leagueId + " 16 强对阵数量异常：" + round2.Count);
                log.AppendLine("cupFormat " + leagueId + " n=" + n + " prelim=" + opening.Count +
                    " byes=" + save.Cup.ByeIds.Count + " champion=" + save.Cup.Champion);

                SaveGame europe = Career.NewCareer(world, leagueId, teams[0].Id);
                if (europe.Europe == null || europe.Europe.TeamIds.Count != 36)
                    throw new Exception(leagueId + " 欧冠 36 强没有建立");
                if (europe.Europe.TeamIds.Distinct().Count() != 36)
                    throw new Exception(leagueId + " 欧冠出现重复球队");
                foreach (string id in europe.Europe.TeamIds)
                {
                    Team team = world.Team(id);
                    League league;
                    if (team == null || !world.LeagueById.TryGetValue(team.LeagueId, out league) || league.Tier != 1)
                        throw new Exception("欧冠混入非顶级联赛球队：" + id + " / " + (team != null ? team.LeagueId : "?"));
                }
                log.AppendLine("europeQual " + leagueId + " teams=" + europe.Europe.TeamIds.Count + " allTier1=true");

                Fixture leagueFixture = europe.Europe.Fixtures.FirstOrDefault(f => f.Round == 8 && f.Involves(europe.TeamId));
                if (leagueFixture != null)
                {
                    MatchResultData result = PlayQuickForTest(world, europe, leagueFixture);
                    europe.Messages.Clear();
                    EuropeEngine.ApplyUserResult(world, europe, leagueFixture, result);
                    if (europe.Messages.Any(m => m.Subject == "欧冠决赛战罢"))
                        throw new Exception("欧冠联赛阶段被错误显示成决赛");
                    if (!europe.Messages.Any(m => m.Subject == "欧冠联赛阶段第 8 轮战罢"))
                        throw new Exception("欧冠联赛阶段轮次消息缺失");
                }
            }
        }

        /// <summary>34 轮联赛的杯赛/欧冠锚点必须继续向后推，不能退回“今天”。</summary>
        private static void TestCalendarSafety(StringBuilder log)
        {
            foreach (string leagueId in new string[] { "bundesliga", "ligue1" })
            {
                World world = Data.LoadWorld();
                SaveGame save = Career.NewCareer(world, leagueId, world.TeamsByLeague[leagueId][0].Id);
                int total = Career.TotalRounds(save);
                if (total != 34) throw new Exception(leagueId + " 应为 34 轮，实际 " + total);
                DateTime lastLeague = Career.RoundDate(save, total);
                DateTime next = Career.RoundDate(save, total + 1);
                if (next <= lastLeague)
                    throw new Exception(leagueId + " 越界轮次日期没有向后推算：" + next.ToString("yyyy-MM-dd"));
                if (Math.Abs((next.Date - lastLeague.Date).TotalDays - 7) > 0.1)
                    throw new Exception(leagueId + " 越界轮次间隔不是 7 天");
                DateTime previousCup = DateTime.MinValue;
                for (int stage = 1; stage <= 5; stage++)
                {
                    DateTime date = SeasonCalendar.CupTieDate(save, stage);
                    if (date <= previousCup)
                        throw new Exception(leagueId + " 杯赛日期没有递增：stage=" + stage);
                    previousCup = date;
                }
                if (previousCup <= lastLeague)
                    throw new Exception(leagueId + " 杯赛决赛仍在联赛结束前：" + previousCup.ToString("yyyy-MM-dd"));
                DateTime previousEurope = DateTime.MinValue;
                for (int stage = 1; stage <= 5; stage++)
                {
                    DateTime date = SeasonCalendar.EuropeKnockoutDate(save, stage);
                    if (date <= previousEurope)
                        throw new Exception(leagueId + " 欧冠淘汰赛日期没有递增：stage=" + stage);
                    previousEurope = date;
                }
                if (previousEurope <= lastLeague)
                    throw new Exception(leagueId + " 欧冠决赛仍在联赛结束前");
                log.AppendLine("calendar34 " + leagueId + " lastRound=" + lastLeague.ToString("yyyy-MM-dd") +
                    " cupFinal=" + SeasonCalendar.CupTieDate(save, 5).ToString("yyyy-MM-dd") +
                    " europeFinal=" + SeasonCalendar.EuropeKnockoutDate(save, 5).ToString("yyyy-MM-dd"));
            }
        }

        /// <summary>同一球队在联赛、杯赛、欧冠之间任意两场至少隔 3 天（含未来赛程）。</summary>
        private static void TestCompetitionRest(StringBuilder log)
        {
            foreach (string leagueId in new string[] { "bundesliga", "laliga" })
            {
                World world = Data.LoadWorld();
                SaveGame save = Career.NewCareer(world, leagueId, world.TeamsByLeague[leagueId][0].Id);
                Dictionary<string, List<DateTime>> dates = new Dictionary<string, List<DateTime>>();
                foreach (Fixture fixture in SeasonCalendar.AllFixtures(save))
                {
                    DateTime date;
                    if (fixture == null || !DateTime.TryParse(fixture.Date, out date)) continue;
                    foreach (string teamId in new string[] { fixture.HomeId, fixture.AwayId })
                    {
                        List<DateTime> list;
                        if (!dates.TryGetValue(teamId, out list))
                        {
                            list = new List<DateTime>();
                            dates[teamId] = list;
                        }
                        list.Add(date.Date);
                    }
                }
                int tight = 99;
                string tightInfo = "";
                foreach (KeyValuePair<string, List<DateTime>> pair in dates)
                {
                    List<DateTime> list = pair.Value.OrderBy(d => d).ToList();
                    for (int i = 1; i < list.Count; i++)
                    {
                        int gap = (int)(list[i] - list[i - 1]).TotalDays;
                        if (gap < tight)
                        {
                            tight = gap;
                            tightInfo = pair.Key + " " + list[i - 1].ToString("yyyy-MM-dd") + " -> " + list[i].ToString("yyyy-MM-dd");
                        }
                    }
                }
                log.AppendLine("competitionRest " + leagueId + " tightest=" + tight + " (" + tightInfo + ")");
                if (tight < 3) throw new Exception(leagueId + " 跨赛事休息不足：" + tightInfo);
            }
        }

        private static MatchResultData PlayQuickForTest(World world, SaveGame save, Fixture fixture)
        {
            Team home = world.Team(fixture.HomeId);
            Team away = world.Team(fixture.AwayId);
            int seed = Career.SeedFor(save, fixture.Round, fixture.HomeId, fixture.AwayId);
            Tactics homeTactics = home.Id == save.TeamId ? save.Tactics : Career.AiTactics(home, seed);
            Tactics awayTactics = away.Id == save.TeamId ? save.Tactics : Career.AiTactics(away, seed + 17);
            return Career.PlayQuick(world, ClubEngine.PrepareTeam(save, home, fixture.Date),
                ClubEngine.PrepareTeam(save, away, fixture.Date),
                homeTactics, awayTactics, seed,
                ClubEngine.MatchLineup(save, home, homeTactics, fixture.Date),
                ClubEngine.MatchLineup(save, away, awayTactics, fixture.Date));
        }

        /// <summary>平局统计/评论员文案、杯赛重赛提示、点球晋级新闻的语义。</summary>
        private static void TestNewsSemantics(StringBuilder log)
        {
            World world = Data.LoadWorld();
            SaveGame save = Career.NewCareer(world, "laliga", "real-madrid");
            Team user = world.Team(save.TeamId);

            // 1) 联赛平局：射门 25-4、xG 3.71-0.41，不能写“数据几乎打成平手”。
            Fixture leagueFixture = save.Fixtures.First(f => f.Involves(save.TeamId));
            MatchResultData leagueResult = new MatchResultData
            {
                HomeId = leagueFixture.HomeId, AwayId = leagueFixture.AwayId, HomeGoals = 1, AwayGoals = 1
            };
            leagueResult.Stats.PossessionHome = 62;
            leagueResult.Stats.ShotsHome = 25;
            leagueResult.Stats.ShotsAway = 4;
            leagueResult.Stats.OnTargetHome = 10;
            leagueResult.Stats.OnTargetAway = 2;
            leagueResult.Stats.XgHome = 3.71;
            leagueResult.Stats.XgAway = 0.41;
            Newsroom.BuildMatchFeed(world, save, leagueFixture, leagueResult, "");
            List<NewsArticle> leagueNews = Newsroom.ForFixture(save, leagueFixture, "");
            NewsArticle leagueReport = leagueNews.FirstOrDefault(a => a.Category == "比赛");
            if (leagueReport == null) throw new Exception("联赛平局没有生成战报");
            string leagueText = string.Join(" ", leagueReport.Paragraphs.ToArray());
            if (leagueText.Contains("数据几乎打成平手"))
                throw new Exception("明显占优的平局仍被写成数据均势");
            if (!leagueText.Contains("本该拿走胜利") && !leagueText.Contains("半场攻防") &&
                !leagueText.Contains("数据优势很明显"))
                throw new Exception("平局战报没有使用占优方统计句：" + leagueText);
            CheckManagerQuoteDedupe(leagueReport, "联赛平局");
            NewsArticle leaguePundit = leagueNews.FirstOrDefault(a => a.Category == "评论");
            if (leaguePundit != null && string.Join(" ", leaguePundit.Paragraphs.ToArray()).Contains("好的胜利"))
                throw new Exception("平局评论员专栏仍使用有胜者的句式");

            // 2) 杯赛早期平局：要提示重赛，且不能出现联赛词汇。
            Fixture cupTie = CupEngine.UserFixture(world, save);
            if (cupTie == null) throw new Exception("找不到杯赛测试场次");
            MatchResultData cupResult = PlayCupTie(world, save, cupTie);
            cupResult.HomeGoals = 1;
            cupResult.AwayGoals = 1;
            CupEngine.ApplyUserResult(world, save, cupTie, cupResult);
            List<NewsArticle> cupNews = Newsroom.ForFixture(save, cupTie, "国内杯赛");
            NewsArticle cupReport = cupNews.FirstOrDefault(a => a.Category == "比赛");
            if (cupReport == null) throw new Exception("杯赛平局没有生成战报");
            if (!cupReport.Paragraphs.Any(p => p.Contains("重赛")))
                throw new Exception("杯赛平局新闻没有提示重赛");
            CheckCompetitionNewsText(cupNews, "杯赛重赛");

            // 3) 点球晋级：新闻必须按最终胜者写，发布会不能再用平局措辞。
            Fixture final = new Fixture();
            final.HomeId = save.TeamId;
            final.AwayId = "barcelona";
            final.Round = 5;
            final.Date = "2099-05-08";
            final.Played = true;
            final.HomeGoals = 1;
            final.AwayGoals = 1;
            final.ExtraTimePlayed = true;
            final.HomeExtraGoals = 0;
            final.AwayExtraGoals = 0;
            final.HomePenalties = 4;
            final.AwayPenalties = 3;
            MatchResultData finalResult = new MatchResultData
            {
                HomeId = final.HomeId, AwayId = final.AwayId, HomeGoals = 1, AwayGoals = 1
            };
            Newsroom.BuildMatchFeed(world, save, final, finalResult, "国内杯赛");
            List<NewsArticle> finalNews = Newsroom.ForFixture(save, final, "国内杯赛");
            NewsArticle finalReport = finalNews.FirstOrDefault(a => a.Category == "比赛");
            NewsArticle finalPresser = finalNews.FirstOrDefault(a => a.Category == "发布会");
            if (finalReport == null || finalPresser == null)
                throw new Exception("点球大战没有生成战报/发布会");
            if (!finalReport.Paragraphs.Any(p => p.Contains("点球大战 4-3") && p.Contains(user.Short + "胜出")))
                throw new Exception("点球晋级战报没有写最终胜者");
            if (!finalPresser.Title.Contains(user.Short))
                throw new Exception("点球晋级发布会标题仍按平局生成：" + finalPresser.Title);
            string[] drawManagerQuotes = Newsroom.Corpus.Banks["manager_draw"];
            if (finalPresser.Quotes.Count == 0 ||
                drawManagerQuotes.Contains(finalPresser.Quotes[0].Text))
                throw new Exception("点球晋级发布会仍引用平局主帅句式");
            CheckCompetitionNewsText(finalNews, "点球晋级");

            Fixture europe = new Fixture();
            europe.HomeId = save.TeamId;
            europe.AwayId = "bayern";
            europe.Round = 2;
            europe.Date = "2099-09-20";
            europe.Played = true;
            europe.HomeGoals = 1;
            europe.AwayGoals = 1;
            europe.ExtraTimePlayed = true;
            europe.HomePenalties = 5;
            europe.AwayPenalties = 4;
            MatchResultData europeResult = new MatchResultData
            {
                HomeId = europe.HomeId, AwayId = europe.AwayId, HomeGoals = 1, AwayGoals = 1
            };
            Newsroom.BuildMatchFeed(world, save, europe, europeResult, "欧冠");
            List<NewsArticle> europeNews = Newsroom.ForFixture(save, europe, "欧冠");
            if (!europeNews.Any(a => a.Category == "比赛" &&
                a.Paragraphs.Any(p => p.Contains("点球大战 5-4"))))
                throw new Exception("欧冠点球晋级新闻没有写最终结果");
            CheckCompetitionNewsText(europeNews, "欧冠");
            log.AppendLine("newsSemantics leagueDraw=ok cupReplay=ok penaltyWinner=" + user.Short +
                " pk=4-3 uclPk=5-4");
        }

        private static void CheckManagerQuoteDedupe(NewsArticle article, string label)
        {
            List<NewsQuote> managers = article.Quotes.Where(q => q != null && q.Role == "赛后发布会").ToList();
            if (managers.Count >= 2 && managers[0].Text == managers[1].Text)
                throw new Exception(label + "：平局两位主帅的引语重复");
        }

        private static void CheckCompetitionNewsText(List<NewsArticle> articles, string label)
        {
            foreach (NewsArticle article in articles)
            {
                List<string> texts = new List<string>();
                texts.Add(article.Title);
                texts.Add(article.Deck);
                if (article.Paragraphs != null) texts.AddRange(article.Paragraphs);
                texts.Add(article.Body);
                if (article.Quotes != null) foreach (NewsQuote quote in article.Quotes) if (quote != null) texts.Add(quote.Text);
                if (article.Comments != null) foreach (NewsComment comment in article.Comments) if (comment != null) texts.Add(comment.Text);
                foreach (string text in texts)
                {
                    if (string.IsNullOrEmpty(text)) continue;
                    if (text.Contains("三分") || text.Contains("积分榜") || text.Contains("西甲"))
                        throw new Exception(label + " 出现联赛专用词汇：" + text);
                }
            }
        }

        /// <summary>英超圣诞赛程：节礼日、跨年连轴，以及和欧战错开的联赛改期。</summary>
        private static void TestEnglishSchedule(StringBuilder log)
        {
            World world = Data.LoadWorld();
            Team city = world.Team("man-city");
            if (city == null) throw new Exception("缺少英超球队数据");
            SaveGame save = Career.NewCareer(world, "pl", city.Id);

            bool boxing = save.RoundDates.Any(d => d.EndsWith("-12-26"));
            if (!boxing) throw new Exception("英超没有节礼日比赛");
            int decemberRounds = save.RoundDates.Count(d => d.Contains("-12-"));
            log.AppendLine("plDecemberRounds=" + decemberRounds + " boxingDay=" + boxing);
            if (decemberRounds < 5) throw new Exception("英超 12 月赛程太少：" + decemberRounds);

            int shortRest = 0;
            Fixture tightest = null;
            int tightestRest = 99;
            foreach (Fixture fixture in save.Fixtures)
            {
                int rest = SeasonCalendar.RestDays(save, fixture.HomeId, fixture.Date);
                if (rest <= 4) shortRest++;
                if (rest < tightestRest) { tightestRest = rest; tightest = fixture; }
            }
            if (shortRest < 40) throw new Exception("英超没有形成密集赛程：" + shortRest);
            if (tightestRest < 3) throw new Exception("英超出现三天内两赛：" + tightestRest + "（第 " + tightest.Round + " 轮）");

            int moved = save.Fixtures.Count(f => !string.IsNullOrEmpty(f.Note) && f.Note.StartsWith("改期"));
            if (moved == 0) throw new Exception("英超没有因为杯赛/欧战改期");
            log.AppendLine("plShortRest=" + shortRest + " tightest=" + tightestRest + " moved=" + moved +
                " firstNote=" + save.Fixtures.First(f => !string.IsNullOrEmpty(f.Note)).Note);
        }

        /// <summary>暂停指挥：一场 1-2 次，且不同比赛的类型要不一样。</summary>
        private static void TestDecisionPacing(StringBuilder log)
        {
            List<string> rows = DecisionSamples(12, false);
            int min = 99;
            int max = 0;
            HashSet<string> types = new HashSet<string>();
            foreach (string row in rows)
            {
                string[] parts = row.Split(',');
                int count = int.Parse(parts[1]);
                if (count < min) min = count;
                if (count > max) max = count;
                foreach (string type in parts[2].Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                    types.Add(type);
            }
            log.AppendLine("decisionsPerMatch=" + min + "-" + max + " types=" + types.Count +
                " (" + string.Join(",", types.ToArray()) + ")");
            if (max > 2) throw new Exception("一场比赛的暂停次数超过 2 次：" + max);
            if (min < 1) throw new Exception("有比赛完全没有暂停指挥");
            if (types.Count < 2) throw new Exception("12 场比赛只有一种指挥类型");
        }

        /// <summary>训练模型：体能与比赛状态都要能显著影响战力，长期不训练必须掉状态。</summary>
        private static void TestTrainingModel(StringBuilder log)
        {
            double fresh = ClubEngine.ReadinessFactor(100, 100);
            double rusty = ClubEngine.ReadinessFactor(100, 10);
            double tired = ClubEngine.ReadinessFactor(40, 100);
            log.AppendLine("readiness fresh=" + fresh.ToString("0.000") + " rusty=" + rusty.ToString("0.000") +
                " tired=" + tired.ToString("0.000"));
            if (fresh - rusty < 0.15) throw new Exception("比赛状态对战力影响太小");
            if (fresh - tired < 0.08) throw new Exception("体能对战力影响太小");
            if (!(ClubEngine.TrainingRecovery("rest") > ClubEngine.TrainingRecovery("recovery") &&
                  ClubEngine.TrainingRecovery("recovery") > ClubEngine.TrainingRecovery("balanced") &&
                  ClubEngine.TrainingRecovery("balanced") > ClubEngine.TrainingRecovery("intense")))
                throw new Exception("训练计划的体能恢复梯度异常");

            World restingWorld = Data.LoadWorld();
            SaveGame resting = Career.NewCareer(restingWorld, "laliga", "real-madrid");
            if (ClubEngine.SetTrainingPlan(resting, "rest") == "无效的训练计划") throw new Exception("不支持放假计划");
            for (int i = 0; i < 4; i++) ClubEngine.StartRound(restingWorld, resting);

            World intenseWorld = Data.LoadWorld();
            SaveGame intense = Career.NewCareer(intenseWorld, "laliga", "real-madrid");
            ClubEngine.SetTrainingPlan(intense, "intense");
            for (int i = 0; i < 4; i++) ClubEngine.StartRound(intenseWorld, intense);

            double restSharp = restingWorld.Team(resting.TeamId).Players.Average(p => ClubEngine.SharpnessFor(resting, p));
            double intenseSharp = intenseWorld.Team(intense.TeamId).Players.Average(p => ClubEngine.SharpnessFor(intense, p));
            log.AppendLine("sharpness rest=" + restSharp.ToString("0.0") + " intense=" + intenseSharp.ToString("0.0"));
            if (restSharp > 40) throw new Exception("放假 4 周后状态没有下降：" + restSharp);
            if (intenseSharp < 80) throw new Exception("高强度训练没有提升状态：" + intenseSharp);
            if (intenseSharp - restSharp < 30) throw new Exception("训练计划对状态的影响太小");
        }

        private static void Trace(string path, string message)
        {
            try { File.AppendAllText(path, message + "\n", Encoding.UTF8); }
            catch { }
        }

        private static void RunScreens(World world, string outputDir, StringBuilder log)
        {
            string trace = Path.Combine(outputDir, "trace.log");
            Trace(trace, "login");
            using (LoginForm login = new LoginForm())
            {
                login.Show();
                Pump();
                Shot(login, Path.Combine(outputDir, "00-login.png"));
                login.Close();
            }

            Trace(trace, "form");
            using (MainForm form = new MainForm(world, null))
            {
                Trace(trace, "show");
                form.Show();
                Pump();
                log.AppendLine("formAutoScroll=" + form.AutoScroll);
                DumpControls(form, 0, log);
                Shot(form, Path.Combine(outputDir, "01-start.png"));

                Trace(trace, "start-career");
                form.StartCareer(world.Team("real-madrid"));
                Pump();
                Shot(form, Path.Combine(outputDir, "02-home.png"));
                Trace(trace, "home-shot");

                form.ShowSquad("squad");
                Pump();
                Shot(form, Path.Combine(outputDir, "03-squad.png"));

                form.ShowSquad("lineup");
                Pump();
                Shot(form, Path.Combine(outputDir, "04-lineup.png"));
                SquadView squadPicker = form.CurrentView as SquadView;
                if (squadPicker != null)
                {
                    squadPicker.OpenPickerForTest(0);
                    Pump();
                    Shot(form, Path.Combine(outputDir, "45-lineup-picker.png"));
                    string batch = squadPicker.AssignTwoForTest();
                    log.AppendLine("lineupBatch=" + batch);
                    if (!batch.Contains("changed=2") || !batch.Contains("panelOpen=True"))
                        throw new Exception("首发调整不能连续改多人：" + batch);
                    squadPicker.ClosePickerForTest();
                    Pump();
                }

                form.ShowSquad("tactics");
                Pump();
                Shot(form, Path.Combine(outputDir, "05-tactics.png"));

                form.ShowSquad("training");
                Pump();
                Shot(form, Path.Combine(outputDir, "36-training.png"));

                form.ShowTransfer("market");
                Pump();
                Shot(form, Path.Combine(outputDir, "14-transfer-market.png"));

                form.ShowTransfer("contracts");
                Pump();
                Shot(form, Path.Combine(outputDir, "15-contracts.png"));

                form.ShowYouth();
                Pump();
                Shot(form, Path.Combine(outputDir, "16-youth.png"));
                YouthView youthView = form.CurrentView as YouthView;
                if (youthView != null) youthView.OpenScoutTabForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "16b-scouts.png"));

                form.ShowOffice("board");
                Pump();
                Shot(form, Path.Combine(outputDir, "17-office-board.png"));

                form.ShowOffice("players");
                Pump();
                Shot(form, Path.Combine(outputDir, "18-office-players.png"));

                form.ShowOffice("fans");
                Pump();
                Shot(form, Path.Combine(outputDir, "19-office-fans.png"));

                for (int i = 0; i < 3; i++)
                    form.Save.FormResults.Insert(0, new ResultRecord { Round = i + 1, OpponentId = "barcelona", Home = true, GoalsFor = 2, GoalsAgainst = 0, Competition = i == 1 ? "欧冠" : (i == 2 ? "国内杯赛" : "联赛"), Stage = "测试", Outcome = "W" });
                ClubEngine.MaybeSponsorOffer(form.World, form.Save);
                form.ShowOffice("sponsor");
                Pump();
                Shot(form, Path.Combine(outputDir, "32-sponsor.png"));

                form.ShowOffice("finance");
                Pump();
                Shot(form, Path.Combine(outputDir, "39-finance.png"));

                using (SaveSlotForm slots = new SaveSlotForm(form.World, form.Save))
                {
                    slots.Show();
                    Pump();
                    Shot(slots, Path.Combine(outputDir, "41-save-slots.png"));
                    slots.Close();
                }

                form.ShowOffice("news");
                Pump();
                Shot(form, Path.Combine(outputDir, "33-media.png"));

                form.ShowOffice("inbox");
                Pump();
                Shot(form, Path.Combine(outputDir, "20-office-inbox.png"));

                form.ShowOffice("board");
                Pump();
                OfficeView boardTalk = form.CurrentView as OfficeView;
                if (boardTalk != null) boardTalk.OpenBoardTalkForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "21-board-talk.png"));

                form.ShowOffice("players");
                Pump();
                OfficeView playerTalk = form.CurrentView as OfficeView;
                if (playerTalk != null) playerTalk.OpenPlayerTalkForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "22-player-talk.png"));

                form.ShowTransfer("market");
                Pump();
                TransferView transferTalk = form.CurrentView as TransferView;
                if (transferTalk != null) transferTalk.OpenFirstOfferForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "23-transfer-offer.png"));

                form.ShowTransfer("market");
                Pump();
                transferTalk = form.CurrentView as TransferView;
                if (transferTalk != null) transferTalk.OpenFirstLoanForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "24-loan-offer.png"));

                form.ShowTransfer("contracts");
                Pump();
                transferTalk = form.CurrentView as TransferView;
                if (transferTalk != null) transferTalk.OpenFirstSaleForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "25-sale-offer.png"));

                form.ShowTransfer("market");
                Pump();
                transferTalk = form.CurrentView as TransferView;
                if (transferTalk != null) transferTalk.OpenBudgetAllocForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "26-budget-alloc.png"));

                form.ShowTransfer("contracts");
                Pump();
                transferTalk = form.CurrentView as TransferView;
                if (transferTalk != null) transferTalk.OpenFirstRenewForTest();
                Pump();
                Shot(form, Path.Combine(outputDir, "27-renew-offer.png"));

                form.ShowTable();
                Pump();
                Shot(form, Path.Combine(outputDir, "06-table.png"));

                form.ShowFixtures();
                Pump();
                Shot(form, Path.Combine(outputDir, "07-fixtures.png"));

                form.ShowEurope();
                Pump();
                Shot(form, Path.Combine(outputDir, "31-europe.png"));
                UserMatchInfo orderNext = form.NextMatch();
                if (orderNext == null || !orderNext.IsLeague)
                    throw new Exception("赛季开始时下一场不是联赛：" + (orderNext != null ? orderNext.Competition : "none"));
                form.ShowEuropeMatch();
                Pump();
                if (form.CurrentView is MatchView)
                    throw new Exception("欧冠可以跳过更早的联赛开踢");
                for (int i = 0; i < 20 && !form.Save.Europe.Finished; i++)
                {
                    Fixture euroFixture = EuropeEngine.UserFixture(form.World, form.Save);
                    if (euroFixture == null) break;
                    MatchResultData euroResult = PlayQuickForTest(form.World, form.Save, euroFixture);
                    form.ApplyEuropeResult(euroFixture, euroResult);
                }
                Pump();
                form.ShowEurope();
                Pump();
                Shot(form, Path.Combine(outputDir, "38-europe-knockout.png"));
                log.AppendLine("europeMatchday=" + form.Save.Europe.CompletedMatchdays +
                    " knockout=" + form.Save.Europe.Knockout.Count +
                    " europeFinished=" + form.Save.Europe.Finished);

                form.ShowCup();
                Pump();
                Shot(form, Path.Combine(outputDir, "37-cup.png"));
                form.ShowCupMatch();
                Pump();
                if (form.CurrentView is MatchView)
                    throw new Exception("杯赛可以跳过更早的联赛开踢");
                log.AppendLine("matchOrderGuard=ok");
                Fixture cupFixture = CupEngine.UserFixture(form.World, form.Save);
                if (cupFixture != null)
                {
                    MatchResultData cupResult = PlayQuickForTest(form.World, form.Save, cupFixture);
                    form.ApplyCupResult(cupFixture, cupResult);
                }
                Pump();
                log.AppendLine("cupStage=" + form.Save.Cup.Stage + " cupFinished=" + form.Save.Cup.Finished);

                form.SendScout();
                Pump();
                form.ShowMatch();
                Pump();
                Shot(form, Path.Combine(outputDir, "08-match-pre.png"));

                MatchView matchView = form.CurrentView as MatchView;
                if (matchView != null)
                {
                    string fitnessId = form.Save.Lineup.FirstOrDefault(id => form.World.Player(id) != null);
                    if (!string.IsNullOrEmpty(fitnessId))
                    {
                        int originalFitness;
                        if (!form.Save.Fitness.TryGetValue(fitnessId, out originalFitness)) originalFitness = 100;
                        form.Save.Fitness[fitnessId] = 55;
                        matchView.RebuildMatchForTest();
                        int rebuiltFitness = matchView.MatchFitnessForTest(fitnessId);
                        form.Save.Fitness[fitnessId] = originalFitness;
                        matchView.RebuildMatchForTest();
                        log.AppendLine("rebuildFitness=" + rebuiltFitness);
                        if (rebuiltFitness != 55)
                            throw new Exception("赛前确认首发重建比赛后体能表丢失：" + rebuiltFitness);
                    }
                    matchView.OpenInstructionsForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "40-instructions.png"));
                    matchView.HideOverlaysForTest();
                    matchView.OpenScoutReportForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "29-scout-report.png"));
                    matchView.HideOverlaysForTest();
                    matchView.OpenPreLineupForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "34-pre-lineup.png"));
                    string preDemo = matchView.MakePreLineupDemoForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "34b-pre-lineup-batch.png"));
                    log.AppendLine("multiLineup=" + preDemo);
                    if (!preDemo.StartsWith("preChanges=2")) throw new Exception("首发调整不能连续改多人：" + preDemo);
                    if (!preDemo.Contains("duplicates=0")) throw new Exception("调整首发后出现重复球员：" + preDemo);
                    string preReset = matchView.ResetPreLineupForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "34c-pre-lineup-reset.png"));
                    log.AppendLine("resetLineup=" + preReset);
                    if (!preReset.StartsWith("changes=0") || !preReset.Contains("duplicates=0"))
                        throw new Exception("撤销全部后首发/替补没有恢复：" + preReset);
                    matchView.HideOverlaysForTest();
                    matchView.ScrollToForTest(140);
                    Pump();
                    Shot(form, Path.Combine(outputDir, "08b-pre-pitch.png"));
                    matchView.ResetScroll();
                    matchView.OpenLineupConfirmForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "28-lineup-confirm.png"));
                    matchView.HideOverlaysForTest();
                    matchView.HideOverlaysForTest();
                    // 先截暂停指挥（自然触发，可能是 VAR / 体能 / 冲突 / 机会），再截普通直播画面。
                    matchView.PrepareDecisionForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "44-decision.png"));
                    log.AppendLine("decisionShot=" + (matchView.DecisionTypeForTest ?? "-"));
                    matchView.ResolvePendingForTest();
                    Pump();
                    matchView.HideOverlaysForTest();
                    matchView.PrepareLiveShot(23);
                    Pump();
                    Shot(form, Path.Combine(outputDir, "09-match-live.png"));
                    string exhaustedInjury = matchView.ExhaustedSubsInjuryForTest();
                    log.AppendLine("injuredWithFiveSubs=" + exhaustedInjury);
                    if (!exhaustedInjury.Contains("canClose=True") || !exhaustedInjury.Contains("closed=True"))
                        throw new Exception("换人名额用完后的伤病面板无法关闭：" + exhaustedInjury);
                    matchView.PreparePitchShot();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "09b-match-pitch.png"));
                    matchView.HideOverlaysForTest();
                    string modalPause = matchView.ModalPauseForTest();
                    log.AppendLine("modalPause=" + modalPause);
                    if (!modalPause.Contains("paused=True") || !modalPause.Contains("stopped=True") ||
                        !modalPause.Contains("resumed=True"))
                        throw new Exception("模态窗口没有暂停/恢复直播计时：" + modalPause);
                    matchView.OpenSubsForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "30-subs.png"));
                    string multiSubs = matchView.MakeSubsForTest(2);
                    Pump();
                    Shot(form, Path.Combine(outputDir, "30b-subs-batch.png"));
                    log.AppendLine("multiSubs=" + multiSubs);
                    if (!multiSubs.Contains("subs=2") || !multiSubs.Contains("panelOpen=True"))
                        throw new Exception("换人面板不支持连续换人：" + multiSubs);
                    matchView.HideOverlaysForTest();
                    Trace(trace, "quick-sim");
                    matchView.PrepareHalftimeForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "11-halftime.png"));
                    matchView.StartTimerForTest();
                    Thread.Sleep(700);
                    Pump();
                    matchView.StopTimerForTest();
                    log.AppendLine("timerMinute=" + matchView.CurrentMinuteForTest);
                    matchView.QuickSimulateForTest();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "10-match-fulltime.png"));
                    form.ShowNews();
                    Pump();
                    Shot(form, Path.Combine(outputDir, "35-news.png"));
                    NewsView newsView = form.CurrentView as NewsView;
                    if (newsView == null) throw new Exception("新闻中心没有打开");
                    string newsDetail = newsView.OpenRichestForTest();
                    if (string.IsNullOrEmpty(newsDetail)) throw new Exception("新闻中心没有可打开的稿件");
                    Pump();
                    Shot(form, Path.Combine(outputDir, "35b-news-detail.png"));
                    newsView.ScrollToForTest(650);
                    Pump();
                    Shot(form, Path.Combine(outputDir, "35c-news-comments.png"));
                    newsView.ResetScroll();
                    newsView.BackForTest();
                    Pump();
                    log.AppendLine("newsDetail=" + newsDetail + " total=" + newsView.VisibleArticleCountForTest());
                    if (form.Save.CurrentRound != 1) throw new Exception("UI 快速模拟没有推进轮次");
                    if (!form.Save.Fixtures.Any(f => f.Round == 1 && f.Played)) throw new Exception("UI 比赛结果没有写入赛程");
                    Storage.Save(form.Save);
                    SaveGame reload = Storage.Load();
                    if (reload == null || reload.CurrentRound != 1) throw new Exception("存档写入/读取失败");
                    log.AppendLine("uiMatchRound=" + form.Save.CurrentRound);
                }

                // 国际比赛日：第 4 轮结束后国脚被征召，界面要能看出是谁离队。
                for (int i = 0; i < 3; i++) form.QuickPlayCurrentRound();
                Pump();
                form.ShowSquad("squad");
                Pump();
                Shot(form, Path.Combine(outputDir, "42-international-callups.png"));
                form.ShowHome();
                Pump();
                Shot(form, Path.Combine(outputDir, "43-international-home.png"));
                log.AppendLine("intlScreensRound=" + form.Save.CurrentRound + " own=" +
                    InternationalEngine.Duty(form.Save).Count + " pending=" + form.Save.InternationalPending);
                if (InternationalEngine.Duty(form.Save).Count == 0) throw new Exception("界面没有国家队征召记录");
                if (!form.Save.InternationalPending) throw new Exception("界面状态里没有待归队的国脚");

                form.ShowOffice("events");
                Pump();
                Shot(form, Path.Combine(outputDir, "46-events-feed.png"));
                log.AppendLine("dayEvents=" + form.Save.DayEvents.Count +
                    " multiDays=" + form.Save.DayEvents.GroupBy(e => e.Date).Count(g => g.Count() >= 2));
                if (form.Save.DayEvents.Count == 0) throw new Exception("界面里没有每日动态");
                form.ShowOffice("board");
                Pump();
                Shot(form, Path.Combine(outputDir, "47-board-promises.png"));

                int seasonGuard = 0;
                while (!Career.SeasonComplete(form.Save))
                {
                    if (seasonGuard++ > 45)
                        throw new Exception("UI 生涯轮次没有推进 r=" + form.Save.CurrentRound +
                            " unplayed=" + form.Save.Fixtures.Count(f => !f.Played) +
                            " next=" + (Career.NextUserFixture(form.Save) != null ? Career.NextUserFixture(form.Save).Round.ToString() : "none") +
                            " phase=" + form.Save.Phase);
                    form.QuickPlayCurrentRound();
                }
                Pump();
                if (form.Save.Phase == "finished")
                    throw new Exception("杯赛/欧冠还没结束，赛季被提前标记为 finished");
                UserMatchInfo afterLeague = form.NextMatch();
                if (afterLeague == null || !afterLeague.IsCup)
                    throw new Exception("联赛结束后下一场不是杯赛：" + (afterLeague != null ? afterLeague.Competition : "none"));
                log.AppendLine("afterLeague phase=" + form.Save.Phase + " next=" + afterLeague.Competition + " · " + afterLeague.Stage);
                if (!Career.SeasonFullyComplete(form.Save))
                {
                    form.SimulateRemainingCompetitions();
                    Pump();
                    log.AppendLine("seasonWrap cupFinished=" + form.Save.Cup.Finished +
                        " europeFinished=" + (form.Save.Europe == null ? true : form.Save.Europe.Finished));
                }
                if (!Career.SeasonFullyComplete(form.Save)) throw new Exception("模拟剩余赛事后赛季仍未全部结束");
                form.ShowHome();
                Pump();
                Shot(form, Path.Combine(outputDir, "12-season-end.png"));
                log.AppendLine("seasonEndRound=" + form.Save.CurrentRound +
                    (form.Save.CurrentRound > 38 ? " (含延期补赛)" : ""));
                if (!Career.SeasonComplete(form.Save)) throw new Exception("UI 生涯还有未踢完的联赛比赛");
                if (form.Save.CurrentRound < 38) throw new Exception("UI 生涯没有踢完 38 轮");
                log.AppendLine("seasonGate cupFinished=" + form.Save.Cup.Finished +
                    " europeFinished=" + (form.Save.Europe == null ? true : form.Save.Europe.Finished));
                form.StartNextSeason();
                Pump();
                Shot(form, Path.Combine(outputDir, "13-new-season.png"));
                if (form.Save.Season != 2027) throw new Exception("新赛季没有正确开启");
                if (Career.TotalRounds(form.Save) != 38) throw new Exception("新赛季赛程异常");
                log.AppendLine("nextSeason=" + form.Save.Season);
                log.AppendLine("aiYouth=" + form.Save.AiYouth.Values.Sum(v => v.Count) +
                    " aiSponsors=" + form.Save.AiSponsors.Count + " aiBudgets=" + form.Save.AiBudgets.Count);

                // 设置页与界面缩放：标准 100% 截一张，120% 截一张并验证内容/外壳命中区域。
                form.ShowSettings();
                Pump();
                Shot(form, Path.Combine(outputDir, "48-settings.png"));
                SettingsView settingsView = form.CurrentView as SettingsView;
                if (settingsView == null) throw new Exception("设置页没有打开");
                int standardWidth = settingsView.Width;
                AppSettings.SetScaleIndex(3);
                form.ApplyUiScale();
                EnsureNormal(form);
                Pump();
                int largeWidth = settingsView.Width;
                int expectedLarge = (int)Math.Round(form.ClientSize.Width / 1.2) - 232;
                if (Math.Abs(largeWidth - expectedLarge) > 2)
                    throw new Exception("界面缩放后内容逻辑宽度异常：" + largeWidth + " / " + expectedLarge);
                Shot(form, Path.Combine(outputDir, "48b-settings-large.png"));
                Rectangle scaleTile = settingsView.HitBoundsForTest("scale-2");
                if (scaleTile.IsEmpty) throw new Exception("设置页没有缩放选项的点击区域");
                int tileX = (int)Math.Round((scaleTile.X + scaleTile.Width / 2.0) * AppSettings.UiScale);
                int tileY = (int)Math.Round((scaleTile.Y + scaleTile.Height / 2.0) * AppSettings.UiScale);
                string contentHit = settingsView.HitKeyAtForTest(tileX, tileY);
                if (contentHit != "scale-2") throw new Exception("缩放后设置页点击区域错位：" + contentHit);
                Rectangle nav = form.ShellHitBoundsForTest("settings");
                if (nav.IsEmpty) throw new Exception("侧边栏没有设置入口");
                int navX = (int)Math.Round((nav.X + nav.Width / 2.0) * AppSettings.UiScale);
                int navY = (int)Math.Round((nav.Y + nav.Height / 2.0) * AppSettings.UiScale);
                string shellHit = form.ShellHitKeyAtForTest(navX, navY);
                if (shellHit != "settings") throw new Exception("缩放后侧边栏点击区域错位：" + shellHit);
                log.AppendLine("uiScale=1.20 contentWidth=" + standardWidth + "->" + largeWidth +
                    " shellHit=" + shellHit + " contentHit=" + contentHit);
                form.ShowHome();
                Pump();
                Shot(form, Path.Combine(outputDir, "49-home-large.png"));
                form.ShowSquad("squad");
                Pump();
                Shot(form, Path.Combine(outputDir, "50-squad-large.png"));
                form.ShowTable();
                Pump();
                Shot(form, Path.Combine(outputDir, "51-table-large.png"));
                form.ShowNews();
                Pump();
                Shot(form, Path.Combine(outputDir, "52-news-large.png"));
                AppSettings.SetScaleIndex(1);
                form.ApplyUiScale();
                Pump();
                form.ShowSettings();
                Pump();
                Shot(form, Path.Combine(outputDir, "48c-settings-restored.png"));

                form.Close();
                log.AppendLine("mainScreens=63");
            }

            SaveGame firedDemo = Career.NewCareer(world, "laliga", "real-madrid");
            firedDemo.CurrentRound = 12;
            firedDemo.Confidence = 12;
            firedDemo.FormResults.Add(new ResultRecord { Round = 12, OpponentId = "barcelona", Home = true, GoalsFor = 0, GoalsAgainst = 1, Competition = "联赛", Stage = "第 12 轮", Outcome = "L" });
            firedDemo.FormResults.Add(new ResultRecord { Round = 11, OpponentId = "valencia", Home = false, GoalsFor = 0, GoalsAgainst = 2, Competition = "联赛", Stage = "第 11 轮", Outcome = "L" });
            firedDemo.FormResults.Add(new ResultRecord { Round = 1, OpponentId = "atletico", Home = false, GoalsFor = 1, GoalsAgainst = 1, Competition = "国内杯赛", Stage = "8 强", Outcome = "D" });
            firedDemo.FormResults.Add(new ResultRecord { Round = 2, OpponentId = "sevilla", Home = true, GoalsFor = 2, GoalsAgainst = 0, Competition = "欧冠", Stage = "联赛阶段第 2 轮", Outcome = "W" });
            ClubEngine.CheckBoardDismissal(world, firedDemo, "连续失利导致董事会失去信任", firedDemo.CurrentDate);
            if (!firedDemo.Sacked) throw new Exception("下课测试存档没有进入已解雇状态");
            using (MainForm firedForm = new MainForm(world, firedDemo))
            {
                firedForm.Show();
                Pump();
                firedForm.ShowHome();
                Pump();
                FiredView firedView = firedForm.CurrentView as FiredView;
                if (firedView == null) throw new Exception("已解雇存档没有打开下课界面");
                if (firedView.HitBoundsForTest("fired-restart").IsEmpty)
                    throw new Exception("下课界面没有重新开始入口");
                Shot(firedForm, Path.Combine(outputDir, "53-fired.png"));
                firedForm.Navigate("squad");
                Pump();
                if (!(firedForm.CurrentView is FiredView)) throw new Exception("下课以后仍然可以进入球队页面");
                log.AppendLine("firedScreen=ok confidence=" + firedDemo.Confidence +
                    " date=" + firedDemo.SackedDate + " navigationBlocked=True");
                firedForm.Close();
            }
            log.AppendLine("screens=64");
        }

        private static void DumpControls(Control parent, int depth, StringBuilder log)
        {
            foreach (Control child in parent.Controls)
            {
                ScrollableControl scroll = child as ScrollableControl;
                log.AppendLine(new string(' ', depth * 2) + child.GetType().Name + " " + child.Bounds +
                    (scroll != null ? " autoscroll=" + scroll.AutoScroll : ""));
                if (depth < 3) DumpControls(child, depth + 1, log);
            }
        }

        private static void Pump()
        {
            for (int i = 0; i < 8; i++)
            {
                Application.DoEvents();
                Thread.Sleep(25);
            }
        }

        /// <summary>无交互自测时窗口可能被系统最小化；截图与缩放断言前先恢复，避免只截到标题栏。</summary>
        private static void EnsureNormal(Form form)
        {
            if (form != null && form.WindowState == FormWindowState.Minimized)
                form.WindowState = FormWindowState.Normal;
        }

        private static void Shot(Form form, string path)
        {
            EnsureNormal(form);
            form.Refresh();
            Pump();
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                bitmap.Save(path, ImageFormat.Png);
            }
        }
    }
}
