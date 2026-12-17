using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class MatchView : AppView
    {
        private readonly Fixture fixture;
        private readonly Team home;
        private readonly Team away;
        private readonly bool europeMatch;
        private readonly bool cupMatch;
        private readonly int initialSeed;
        private MatchState match;
        private readonly Timer timer;

        private string phase = "pre";
        private bool running;
        private bool halftimeShown;
        private bool showHalftime;
        private bool showFulltime;
        private bool showTactics;
        private bool showLineupConfirm;
        private bool showSubs;
        private string subOutId = "";
        private string subInId = "";
        private bool forcedSub;
        private string forcedOutId = "";
        private bool subsFromHalftime;
        private string halftimeTactic = "";
        private int injuryScanIndex;
        private bool resultApplied;
        private string preNews = "";
        private string postNews = "";
        private string postFan = "";
        private string postRival = "";
        private string postPundit = "";
        private string penaltyNote = "";
        private bool showScoutReport;
        private bool preNewsLogged;
        private bool showPreLineup;
        private bool showInstructions;
        private string instruction = "";
        /// <summary>首发调整的工作副本：改完多人后再一次性确认。</summary>
        private List<string> preXi = new List<string>();
        private List<string> preBench = new List<string>();
        private List<string> preBenchOriginal = new List<string>();
        private List<string> preOriginal = new List<string>();
        private string preSlotId = "";
        private int preChanges;
        private int speed = 1;
        private string chosenTalk = "";
        private readonly List<SubSuggestion> suggestions = new List<SubSuggestion>();

        private bool HasBlockingOverlay
        {
            get
            {
                return showHalftime || showFulltime || showTactics || showLineupConfirm || showSubs ||
                    showScoutReport || showPreLineup || showInstructions;
            }
        }

        /// <summary>是否正在直播中（可用于离开确认、模态窗口暂停判断）。</summary>
        public bool IsLive
        {
            get { return phase == "live" && !resultApplied && !showFulltime; }
        }

        /// <summary>确认离开后自动结算剩余比赛，避免重进比赛无成本重踢。</summary>
        public void AbandonForNavigation()
        {
            if (IsLive) QuickSim();
        }

        private class SubSuggestion
        {
            public Player In;
            public Player Out;
            public string Slot;
        }

        public override string Title { get { return "比赛中心"; } }
        public override string NavKey { get { return "match"; } }

        public MatchView(MainForm app, Fixture fixture, bool europeMatch = false, bool cupMatch = false) : base(app)
        {
            this.fixture = fixture;
            this.europeMatch = europeMatch;
            this.cupMatch = cupMatch;
            home = app.World.Team(fixture.HomeId);
            away = app.World.Team(fixture.AwayId);
            int seed = Career.SeedFor(app.Save, fixture.Round, fixture.HomeId, fixture.AwayId);
            Tactics homeTactics = home.Id == app.Save.TeamId ? app.Save.Tactics.Clone() : Career.AiTactics(home, seed);
            Tactics awayTactics = away.Id == app.Save.TeamId ? app.Save.Tactics.Clone() : Career.AiTactics(away, seed + 17);

            List<string> homeLineup = ClubEngine.MatchLineup(app.Save, home, homeTactics, fixture.Date);
            List<string> awayLineup = ClubEngine.MatchLineup(app.Save, away, awayTactics, fixture.Date);

            Team simHome = ClubEngine.PrepareTeam(app.Save, home, fixture.Date);
            Team simAway = ClubEngine.PrepareTeam(app.Save, away, fixture.Date);
            match = new MatchState(simHome, simAway, homeTactics, awayTactics, homeLineup, awayLineup, seed, true, app.Save.TeamId, app.Save.FanSupport);
            InitializeMatchFitness();
            match.Weather = Career.WeatherFor(fixture.Round, fixture.HomeId);
            match.Referee = Career.RefereeFor(fixture.Round, fixture.HomeId);
            match.ControlledMorale = app.Save.Morale;
            if (!cupMatch && !europeMatch && app.Save.ScoutMissionRound == fixture.Round && app.Save.ScoutAdopted)
                match.ControlledBoost = app.Save.ScoutCorrect ? 1.05 : 0.97;
            match.ControlledBoost *= FamiliarityBoost();
            preNews = ClubEngine.PreMatchHeadline(app.World, app.Save, fixture);
            this.initialSeed = seed;

            timer = new Timer();
            timer.Interval = 120;
            timer.Tick += delegate { Advance(); };
        }

        public override void OnEnter()
        {
            BuildSuggestions();
        }

        public override void OnLeave()
        {
            timer.Stop();
            timer.Dispose();
        }

        public void PrepareLiveShot(int minute)
        {
            phase = "live";
            running = false;
            timer.Stop();
            match.PlayMinutes(minute);
            Invalidate();
        }

        public void PrepareHalftimeForTest()
        {
            phase = "live";
            running = false;
            timer.Stop();
            int guard = 0;
            while (match.Minute < 45 && guard++ < 60)
            {
                match.PlayMinutes(45);
                while (match.Pending != null)
                    match.ResolvePending(match.DefaultChoice());
            }
            halftimeShown = true;
            showHalftime = true;
            BuildSuggestions();
            Invalidate();
        }

        public void TogglePause()
        {
            if (phase != "live" || showFulltime || showHalftime || match.Pending != null) return;
            // 弹层打开时 ESC 只关闭弹层或保持暂停，绝不能恢复比赛时钟。
            if (showSubs)
            {
                CloseSubsPanel(false);
                return;
            }
            if (showTactics)
            {
                showTactics = false;
                running = false;
                timer.Stop();
                Invalidate();
                return;
            }
            if (showInstructions)
            {
                showInstructions = false;
                running = false;
                timer.Stop();
                Invalidate();
                return;
            }
            if (showScoutReport)
            {
                showScoutReport = false;
                running = false;
                timer.Stop();
                Invalidate();
                return;
            }
            if (showLineupConfirm || showPreLineup) return;
            running = !running;
            if (running) timer.Start(); else timer.Stop();
            Invalidate();
        }

        /// <summary>打开模态窗口前停表；返回之前是否在跑。</summary>
        public bool PauseForModal()
        {
            if (!IsLive || match.Pending != null || HasBlockingOverlay) return false;
            bool wasRunning = running;
            running = false;
            timer.Stop();
            return wasRunning;
        }

        public void ResumeFromModal()
        {
            if (!IsLive || match.Pending != null || HasBlockingOverlay) return;
            running = true;
            timer.Start();
        }

        private void StartLive()
        {
            if (!preNewsLogged && !string.IsNullOrEmpty(preNews))
            {
                App.Save.News.Insert(0, preNews);
                preNewsLogged = true;
                App.AutoSave();
            }
            phase = "live";
            running = true;
            timer.Start();
            Invalidate();
        }

        private void InitializeMatchFitness()
        {
            foreach (Player player in home.Players) match.Fitness[player.Id] = ClubEngine.FitnessFor(App.Save, player);
            foreach (Player player in away.Players) match.Fitness[player.Id] = ClubEngine.FitnessFor(App.Save, player);
        }

        private void Advance()
        {
            if (!running || match.Pending != null || HasBlockingOverlay) return;

            if (match.Minute < 45)
            {
                match.PlayMinutes(Math.Min(45, match.Minute + speed));
                if (match.Pending != null)
                {
                    PauseForOverlay();
                    Invalidate();
                    return;
                }
                if (ScanForInjury()) return;
                if (match.Minute >= 45 && !halftimeShown)
                {
                    halftimeShown = true;
                    showHalftime = true;
                    PauseForOverlay();
                    BuildSuggestions();
                    Invalidate();
                    return;
                }
            }
            else
            {
                match.PlayMinutes(Math.Min(match.LastMinute, match.Minute + speed));
                if (match.Pending != null)
                {
                    PauseForOverlay();
                    Invalidate();
                    return;
                }
                if (ScanForInjury()) return;
                if (match.Minute >= match.LastMinute)
                {
                    Finish();
                    return;
                }
            }
            Invalidate();
        }

        private void PauseForOverlay()
        {
            running = false;
            timer.Stop();
        }

        private void ResolveDecision(string choice)
        {
            match.ResolvePending(choice);
            if (match.Minute >= match.LastMinute || match.Finished)
            {
                Finish();
                return;
            }
            if (match.Minute >= 45 && !halftimeShown)
            {
                halftimeShown = true;
                showHalftime = true;
                PauseForOverlay();
                BuildSuggestions();
                Invalidate();
                return;
            }
            running = true;
            timer.Start();
            Invalidate();
        }

        private void ContinueSecondHalf()
        {
            showHalftime = false;
            running = true;
            timer.Start();
            Invalidate();
        }

        private void Finish()
        {
            if (resultApplied)
            {
                showFulltime = true;
                Invalidate();
                return;
            }
            running = false;
            timer.Stop();
            while (match.Pending != null)
                match.ResolvePending(match.DefaultChoice());
            MatchResultData data = match.FinishMatch();
            resultApplied = true;
            showFulltime = true;
            phase = "fulltime";
            postNews = ClubEngine.PostMatchHeadline(World, App.Save, fixture, data);
            if (!cupMatch && !europeMatch && App.Save.ScoutMissionRound == fixture.Round &&
                App.Save.ScoutAdopted && !App.Save.ScoutCorrect)
                postNews += " 赛前分析组的方案被证明是误导，球队为此付出了代价。";
            if (!string.IsNullOrEmpty(postNews)) App.Save.News.Insert(0, postNews);
            if (!cupMatch && !europeMatch)
            {
                App.Save.ScoutMissionRound = -1;
                App.Save.ScoutAdopted = false;
            }
            if (cupMatch) App.ApplyCupResult(fixture, data);
            else if (europeMatch) App.ApplyEuropeResult(fixture, data);
            else App.ApplyMatchResult(fixture, data);
            if ((cupMatch || europeMatch) && fixture.ExtraTimePlayed)
                penaltyNote = " · 加时 " + fixture.HomeExtraGoals + "-" + fixture.AwayExtraGoals;
            if ((cupMatch || europeMatch) && fixture.HomePenalties > 0)
                penaltyNote += " · 点球 " + fixture.HomePenalties + "-" + fixture.AwayPenalties;
            string competition = cupMatch ? "国内杯赛" : (europeMatch ? "欧冠" : Newsroom.LeagueLabel(App.Save));
            List<NewsArticle> articles = Newsroom.ForFixture(App.Save, fixture, competition);
            NewsArticle media = articles.FirstOrDefault(a => a.Category == "比赛");
            NewsArticle fans = articles.FirstOrDefault(a => a.Category == "球迷");
            NewsArticle pundit = articles.FirstOrDefault(a => a.Category == "评论");
            if (articles.Count == 0)
            {
                List<NewsArticle> all = App.Save.NewsArticles;
                media = all.FirstOrDefault(a => a.Category == "比赛" && a.ClubId == App.Save.TeamId);
                fans = all.FirstOrDefault(a => a.Category == "球迷" && a.ClubId == App.Save.TeamId);
                pundit = all.FirstOrDefault(a => a.Category == "评论");
            }
            if (media != null) postNews = Newsroom.FirstParagraph(media);
            if (fans != null)
            {
                postFan = fans.Title + "。" + Newsroom.FirstParagraph(fans);
                postRival = Newsroom.RivalFanLine(fans, App.Save.TeamId);
            }
            if (pundit != null) postPundit = "AI 评论席：" + pundit.Title;
            Invalidate();
        }

        public void QuickSimulateForTest()
        {
            QuickSim();
        }

        public void OpenPreLineupForTest()
        {
            OpenPreLineup();
        }

        public void OpenInstructionsForTest()
        {
            showInstructions = true;
        }

        public void OpenScoutReportForTest()
        {
            if (!cupMatch && !europeMatch && App.Save.ScoutMissionRound == fixture.Round) showScoutReport = true;
        }

        public void OpenLineupConfirmForTest()
        {
            phase = "pre";
            showLineupConfirm = true;
            Invalidate();
        }

        public void OpenSubsForTest()
        {
            phase = "live";
            OpenSubs(false, "");
        }

        /// <summary>测试用：推进到下一次暂停指挥，截图用。</summary>
        public void PrepareDecisionForTest()
        {
            phase = "live";
            int guard = 0;
            while (match.Pending == null && !match.Finished && guard++ < 120)
                match.PlayMinutes(Math.Min(match.LastMinute, match.Minute + 1));
            Invalidate();
        }


        public string DecisionTypeForTest
        {
            get { return match.Pending != null ? match.Pending.Type : null; }
        }

        public void ResolvePendingForTest()
        {
            if (match.Pending != null) match.ResolvePending(match.DefaultChoice());
            Invalidate();
        }

        /// <summary>测试用：一次性换多人，确认面板保持打开。</summary>
        public void RebuildMatchForTest()
        {
            RebuildMatch();
        }

        /// <summary>测试：打开存档/帮助等模态窗口前停表，关闭后恢复。</summary>
        public string ModalPauseForTest()
        {
            if (phase != "live") phase = "live";
            running = true;
            timer.Start();
            bool paused = PauseForModal();
            bool stopped = !running && !timer.Enabled;
            ResumeFromModal();
            bool resumed = running && timer.Enabled;
            running = false;
            timer.Stop();
            return "paused=" + paused + " stopped=" + stopped + " resumed=" + resumed;
        }

        public int MatchFitnessForTest(string playerId)
        {
            int fitness;
            return match != null && match.Fitness.TryGetValue(playerId, out fitness) ? fitness : -1;
        }

        /// <summary>测试：5 个换人名额用完后再重伤，面板必须能关闭并继续比赛。</summary>
        public string ExhaustedSubsInjuryForTest()
        {
            SimSide side = SaveTeamSide();
            int original = side.SubsUsed;
            Player outPlayer = side.XI.FirstOrDefault(p => p.Position != "GK") ?? side.XI.FirstOrDefault();
            if (outPlayer == null) return "noXI";
            side.SubsUsed = 5;
            OpenSubs(true, outPlayer.Id);
            bool canClose = !forcedSub || side.SubsUsed >= 5 || side.Bench.Count == 0;
            bool opened = showSubs;
            CloseSubsPanel(false);
            string result = "opened=" + opened + " canClose=" + canClose + " closed=" + !showSubs +
                " forced=" + forcedSub;
            side.SubsUsed = original;
            return result;
        }

        public string MakeSubsForTest(int count)
        {
            int done = 0;
            for (int i = 0; i < count; i++)
            {
                SimSide side = SaveTeamSide();
                if (side.SubsUsed >= 5) break;
                List<Player> bench = side.Team.Players
                    .Where(p => !side.XI.Any(x => x.Id == p.Id) && !side.SubbedOff.Contains(p.Id))
                    .OrderByDescending(p => p.Overall).ToList();
                Player outgoing = side.XI.Where(p => p.Position != "GK").LastOrDefault();
                if (bench.Count == 0 || outgoing == null) break;
                subOutId = outgoing.Id;
                subInId = bench[0].Id;
                int before = side.SubsUsed;
                ConfirmSub();
                if (side.SubsUsed <= before) break;
                done++;
            }
            return "subs=" + SaveTeamSide().SubsUsed + " panelOpen=" + showSubs + " done=" + done;
        }

        /// <summary>测试用：连续调整两名首发，验证可以批量改。</summary>
        public string MakePreLineupDemoForTest()
        {
            if (preXi.Count > 1 && preBench.Count > 1)
            {
                preSlotId = preXi[0];
                SwapPreLineup(preBench[0]);
                preSlotId = preXi[1];
                SwapPreLineup(preBench[1]);
            }
            return "preChanges=" + preChanges + " duplicates=" + PreLineupDuplicates();
        }

        /// <summary>测试用：换人后再点「撤销全部」，首发和替补都要回到原样且不能重复。</summary>
        public string ResetPreLineupForTest()
        {
            preSlotId = preXi.Count > 0 ? preXi[0] : "";
            if (preXi.Count > 0 && preBench.Count > 0) SwapPreLineup(preBench[0]);
            ResetPreLineup();
            return "changes=" + preChanges + " duplicates=" + PreLineupDuplicates() +
                " xi=" + preXi.Count + " bench=" + preBench.Count;
        }

        private int PreLineupDuplicates()
        {
            int dup = 0;
            foreach (string id in preXi)
                if (preBench.Contains(id)) dup++;
            return dup;
        }

        public void HideOverlaysForTest()        {
            showLineupConfirm = false;
            showPreLineup = false;
            showInstructions = false;
            showSubs = false;
            showTactics = false;
            showScoutReport = false;
            showHalftime = false;
            forcedSub = false;
            forcedOutId = "";
        }

        public void PreparePitchShot()
        {
            while (match.Pending != null)
                match.ResolvePending(match.DefaultChoice());
            phase = "live";
            running = false;
            timer.Stop();
            showSubs = false;
            Invalidate();
        }

        public void StartTimerForTest()
        {
            phase = "live";
            running = true;
            timer.Start();
        }

        public void StopTimerForTest()
        {
            running = false;
            timer.Stop();
        }

        public int CurrentMinuteForTest { get { return match.Minute; } }

        private void QuickSim()
        {
            running = false;
            timer.Stop();
            while (match.Pending != null)
                match.ResolvePending(match.DefaultChoice());
            int guard = 0;
            while (!match.Finished && guard++ < 200)
            {
                match.PlayMinutes(match.LastMinute);
                if (match.Pending != null)
                    match.ResolvePending(match.DefaultChoice());
            }
            Finish();
        }

        /* ------------------------------------------------------------------ */
        /* 绘制                                                                */
        /* ------------------------------------------------------------------ */

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 30;
            ContentHeight = Math.Max(H, 820);
            Team userTeam = World.Team(App.Save.TeamId);
            bool userHome = fixture.HomeId == userTeam.Id;
            Team opponent = userHome ? away : home;

            string europeStage = App.Save.Europe != null && App.Save.Europe.Knockout != null &&
                App.Save.Europe.Knockout.Contains(fixture) ? EuropeEngine.StageLabel(fixture.Round) : "联赛阶段";
            Theme.Text(g, cupMatch ? "DOMESTIC CUP · " + CupEngine.StageNames[Math.Min(fixture.Round, 5)] :
                europeMatch ? "CHAMPIONS LEAGUE · " + europeStage :
                "MATCHDAY · 第 " + fixture.Round + " 轮 · " + World.LeagueById[App.Save.LeagueId].Short,
                Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, cupMatch ? "杯赛比赛" : europeMatch ? "欧冠比赛" : "比赛中心", Theme.FB(23f), Theme.Ink, pad, 42);
            string dateText;
            DateTime matchDate;
            if ((europeMatch || cupMatch) && DateTime.TryParse(fixture.Date, out matchDate)) dateText = TextUtil.DateLong(matchDate);
            else dateText = TextUtil.DateLong(Career.RoundDate(App.Save, fixture.Round));
            Theme.Text(g, (userHome ? "主场" : "客场") + " · " + dateText +
                " · " + home.Stadium + " · " + match.Weather + " · 裁判 " + match.Referee,
                Theme.F(9.0f), Theme.Muted, pad, 94);

            if (phase == "pre")
            {
                RenderPreMatch(g, pad, 116, W - pad * 2);
                ContentHeight = Math.Max(ContentHeight, 1120);
            }
            else
            {
                RenderLive(g, pad, 108, W - pad * 2);
                ContentHeight = Math.Max(ContentHeight, 800);
            }
        }

        private void RenderPreMatch(Graphics g, int x, int y, int width)
        {
            Rectangle hero = new Rectangle(x, y, width, 252);
            Theme.Card(g, hero, 16);
            using (LinearGradientBrush brush = new LinearGradientBrush(hero, Color.FromArgb(24, 39, 64), Theme.Panel, 0f))
                g.FillRectangle(brush, hero);
            Theme.StrokeRounded(g, hero, 16, Theme.LineSoft, 1);

            Theme.Text(g, "赛前", Theme.FB(8.0f), Theme.Gold, x + 28, y + 22);
            string preDate;
            DateTime parsedDate;
            if ((europeMatch || cupMatch) && DateTime.TryParse(fixture.Date, out parsedDate)) preDate = TextUtil.DateLong(parsedDate);
            else preDate = TextUtil.DateLong(Career.RoundDate(App.Save, fixture.Round));
            Theme.Text(g, preDate + " · 20:00", Theme.F(8.6f), Theme.Muted, x + 28, y + 44);

            int centerX = x + width / 2;
            Rectangle homeShield = new Rectangle(x + 70, y + 72, 76, 76);
            Rectangle awayShield = new Rectangle(x + width - 146, y + 72, 76, 76);
            Theme.Shield(g, homeShield, home.PrimaryColor, home.SecondaryColor, home.Short, true);
            Theme.Shield(g, awayShield, away.PrimaryColor, away.SecondaryColor, away.Short, true);
            Theme.Center(g, home.Name, Theme.FB(14f), Theme.Ink, new Rectangle(x + 28, y + 158, 160, 28));
            Theme.Center(g, away.Name, Theme.FB(14f), Theme.Ink, new Rectangle(x + width - 188, y + 158, 160, 28));
            Theme.Center(g, "VS", Theme.FB(21f), Theme.Dim, new Rectangle(centerX - 50, y + 80, 100, 40));
            Theme.Center(g, "开球时间 20:00", Theme.F(8.2f), Theme.Muted, new Rectangle(centerX - 100, y + 116, 200, 22));
            Theme.Center(g, "天气 " + match.Weather + " · 主裁 " + match.Referee, Theme.F(7.8f), Theme.Dim,
                new Rectangle(centerX - 120, y + 140, 240, 22));

            TeamRating homeRating = Engine.RateXI(Engine.ResolveXI(home, home.Id == App.Save.TeamId ? App.Save.Lineup : null, home.Id == App.Save.TeamId ? App.Save.Tactics : match.Home.Tactics), home.Id == App.Save.TeamId ? App.Save.Tactics : match.Home.Tactics);
            TeamRating awayRating = Engine.RateXI(Engine.ResolveXI(away, away.Id == App.Save.TeamId ? App.Save.Lineup : null, away.Id == App.Save.TeamId ? App.Save.Tactics : match.Away.Tactics), away.Id == App.Save.TeamId ? App.Save.Tactics : match.Away.Tactics);

            DrawRatingLine(g, x + 28, y + 196, 180, "进攻", homeRating.Attack, Theme.Red);
            DrawRatingLine(g, x + width - 208, y + 196, 180, "进攻", awayRating.Attack, Theme.Red);
            DrawRatingLine(g, x + 28, y + 214, 180, "防守", homeRating.Defense, Theme.Blue);
            DrawRatingLine(g, x + width - 208, y + 214, 180, "防守", awayRating.Defense, Theme.Blue);

            Rectangle kick = new Rectangle(centerX - 150, y + 188, 140, 44);
            Theme.Button(g, kick, "确认首发开球", true, Hover("kick"), true);
            AddHit("kick", kick, delegate { showLineupConfirm = true; });
            Rectangle quick = new Rectangle(centerX + 8, y + 188, 140, 44);
            Theme.Button(g, quick, "快速模拟", false, Hover("quick"), true);
            AddHit("quick", quick, QuickSim);

            RenderMediaBanner(g, x, y + 264, width, 58);
            RenderPreInfo(g, x, y + 338, width, 270);
            RenderPreLineups(g, x, y + 626, width, 340);
        }

        private void RenderMediaBanner(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 12);
            Theme.Text(g, "媒体室", Theme.FB(7.8f), Theme.Gold, x + 18, y + 10);
            Theme.Text(g, TextUtil.Short(preNews, 74), Theme.F(8.2f), Theme.Muted, x + 78, y + 11);
            Rectangle lineupButton = new Rectangle(x + width - 390, y + 14, 84, 30);
            Theme.Button(g, lineupButton, "调整首发", false, Hover("pre-lineup"), true);
            AddHit("pre-lineup", lineupButton, delegate { OpenPreLineup(); });
            Rectangle tacticsButton = new Rectangle(x + width - 300, y + 14, 84, 30);
            Theme.Button(g, tacticsButton, "战术", false, Hover("pre-tactics"), true);
            AddHit("pre-tactics", tacticsButton, delegate { showTactics = true; });
            Rectangle instructionButton = new Rectangle(x + width - 210, y + 14, 84, 30);
            Theme.Button(g, instructionButton, "针对性", false, Hover("pre-instruction"), instruction.Length == 0);
            AddHit("pre-instruction", instructionButton, delegate { showInstructions = true; });
            if (!cupMatch && !europeMatch && App.Save.ScoutMissionRound == fixture.Round)
            {
                Rectangle report = new Rectangle(x + width - 120, y + 14, 100, 30);
                Theme.Button(g, report, App.Save.ScoutAdopted ? "已采纳" : "赛前分析", false, Hover("scout-report"), true);
                AddHit("scout-report", report, delegate { showScoutReport = true; });
            }
            else
            {
                Theme.Right(g, "未派分析组", Theme.F(7.2f), Theme.Dim, new Rectangle(x + width - 120, y + 10, 100, 18));
            }
        }

        private void RenderPreLineups(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "双方预计首发", Theme.FB(10f), Theme.Ink, x + 18, y + 14);
            Theme.Text(g, "11 人名单 · 点击上方「调整首发」可改", Theme.F(7.2f), Theme.Dim, x + 170, y + 15);

            int gap = 24;
            int col = (width - gap - 36) / 2;
            RenderPreTeamList(g, x + 18, y + 44, col, "主队 · " + home.Short, home, match.Home, true);
            RenderPreTeamList(g, x + 18 + col + gap, y + 44, col, "客队 · " + away.Short, away, match.Away, false);
        }

        private void RenderPreTeamList(Graphics g, int x, int y, int width, string title, Team team, SimSide side, bool homeSide)
        {
            Theme.Text(g, title, Theme.FB(8.8f), homeSide ? Theme.Gold : Theme.Muted, x, y);
            Theme.Right(g, side.Tactics.Formation, Theme.F(7.4f), Theme.Dim, new Rectangle(x, y, width, 18));
            int rowY = y + 26;
            for (int i = 0; i < side.XI.Count && i < 11; i++)
            {
                Player player = side.XI[i];
                if (i % 2 == 0) Theme.FillRounded(g, new Rectangle(x - 4, rowY - 2, width + 8, 24), 5, Theme.Panel2);
                Theme.Position(g, new Rectangle(x, rowY, 34, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 14), Theme.F(8.2f), team.Id == App.Save.TeamId ? Theme.Ink : Theme.Muted, x + 42, rowY + 1);
                Theme.Right(g, "体" + ClubEngine.FitnessFor(App.Save, player) + " · " + player.Overall,
                    Theme.F(7.2f), Theme.Dim, new Rectangle(x + width - 100, rowY, 98, 18));
                rowY += 24;
            }
        }

        private void RenderPreInfo(Graphics g, int x, int y, int width, int height)
        {
            int gap = 16;
            int left = (width - gap) / 2;
            Rectangle card = new Rectangle(x, y, left, 260);
            Theme.Card(g, card, 14);
            Theme.Text(g, "赛前情报", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "对手危险人物", Theme.F(7.6f), Theme.Dim, x + 20, y + 46);
            Team opponent = home.Id == App.Save.TeamId ? away : home;
            Player danger = opponent.Players.OrderByDescending(p => p.Overall).FirstOrDefault();
            if (danger != null)
            {
                Theme.Position(g, new Rectangle(x + 20, y + 68, 34, 20), danger.Position);
                Theme.Text(g, danger.Name, Theme.FB(9.2f), Theme.Ink, x + 64, y + 68);
                Theme.Text(g, "综合 " + danger.Overall + " · 速度 " + danger.Attributes.Pace + " · 射门 " + danger.Attributes.Finishing,
                    Theme.F(7.4f), Theme.Muted, x + 64, y + 88);
            }

            Theme.Text(g, "天气与裁判", Theme.F(7.6f), Theme.Dim, x + 20, y + 126);
            Theme.Text(g, WeatherTip(match.Weather), Theme.F(8.0f), Theme.Muted, x + 20, y + 148);
            Theme.Text(g, RefereeTip(match.Referee), Theme.F(8.0f), Theme.Muted, x + 20, y + 168);

            Theme.Divider(g, x + 20, y + 198, x + left - 20);
            Theme.Text(g, "你的首发", Theme.F(7.6f), Theme.Dim, x + 20, y + 212);
            Theme.Text(g, App.Save.Tactics.Formation + " · 压迫 " + App.Save.Tactics.Pressing + " · 防线 " + App.Save.Tactics.LineHeight,
                Theme.F(8.2f), Theme.Ink, x + 20, y + 232);

            int rx = x + left + gap;
            Rectangle lineupCard = new Rectangle(rx, y, left, 260);
            Theme.Card(g, lineupCard, 14);
            Theme.Text(g, "首发名单", Theme.FB(10.5f), Theme.Ink, rx + 20, y + 18);
            List<Player> xi = Engine.ResolveXI(World.Team(App.Save.TeamId), App.Save.Lineup, App.Save.Tactics);
            int ry = y + 48;
            for (int i = 0; i < Math.Min(6, xi.Count); i++)
            {
                Player player = xi[i];
                Theme.Position(g, new Rectangle(rx + 20, ry, 30, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 10), Theme.F(8.4f), Theme.Muted, rx + 60, ry + 1);
                Theme.Right(g, player.Overall.ToString(), Theme.F(8.2f), Theme.Dim, new Rectangle(rx + left - 60, ry, 38, 20));
                ry += 30;
            }
            Theme.Right(g, "+ 另外 5 名首发", Theme.F(7.4f), Theme.Dim, new Rectangle(rx, y + 226, left - 20, 20));
        }

        private void DrawRatingLine(Graphics g, int x, int y, int width, string label, double value, Color color)
        {
            Theme.Text(g, label, Theme.F(7.4f), Theme.Muted, x, y);
            Theme.Bar(g, new Rectangle(x + 38, y + 4, width - 78, 5), value, 100, color);
            Theme.Right(g, value.ToString("0.0"), Theme.F(7.2f), Theme.Ink, new Rectangle(x + width - 36, y - 2, 36, 16));
        }

        private string WeatherTip(string weather)
        {
            if (weather == "小雨") return "小雨：传中效率下降，地面配合更容易失误。";
            if (weather == "大风") return "大风：远射和长传更难控制。";
            if (weather == "高温") return "高温：节奏会被拖慢，体能消耗更大。";
            return "晴：没有额外影响，适合正常发挥。";
        }

        private string RefereeTip(string referee)
        {
            if (referee == "严格") return "严格主裁：犯规更容易吃牌，禁区动作要小心。";
            if (referee == "宽松") return "宽松主裁：对抗尺度更大，可以更主动上抢。";
            return "正常主裁：判罚尺度适中。";
        }

        /* ------------------------------------------------------------------ */
        /* 直播界面                                                            */
        /* ------------------------------------------------------------------ */

        private void RenderLive(Graphics g, int x, int y, int width)
        {
            Rectangle score = new Rectangle(x, y, width, 108);
            Theme.Card(g, score, 15);
            bool userHome = home.Id == App.Save.TeamId;
            int centerX = x + width / 2;

            Theme.Shield(g, new Rectangle(x + 24, y + 20, 62, 62), home.PrimaryColor, home.SecondaryColor, home.Short, true);
            Theme.Text(g, home.Name, Theme.FB(13f), Theme.Ink, x + 98, y + 26);
            Theme.Text(g, home.Id == App.Save.TeamId ? "你的球队" : "主队", Theme.F(7.4f), home.Id == App.Save.TeamId ? Theme.Gold : Theme.Muted, x + 98, y + 50);
            Theme.Text(g, match.Home.Tactics.Formation, Theme.F(7.4f), Theme.Dim, x + 98, y + 68);

            Theme.Shield(g, new Rectangle(x + width - 86, y + 20, 62, 62), away.PrimaryColor, away.SecondaryColor, away.Short, true);
            Theme.Right(g, away.Name, Theme.FB(13f), Theme.Ink, new Rectangle(x + width - 330, y + 26, 234, 24));
            Theme.Right(g, away.Id == App.Save.TeamId ? "你的球队" : "客队", Theme.F(7.4f), away.Id == App.Save.TeamId ? Theme.Gold : Theme.Muted, new Rectangle(x + width - 330, y + 50, 234, 18));
            Theme.Right(g, match.Away.Tactics.Formation, Theme.F(7.4f), Theme.Dim, new Rectangle(x + width - 330, y + 68, 234, 18));

            Theme.Center(g, match.Home.Goals + " - " + match.Away.Goals, Theme.FB(27f), Theme.Ink, new Rectangle(centerX - 90, y + 15, 180, 48));
            Theme.Center(g, (match.Pending != null ? "等待指挥" : running ? "● 直播" : "已暂停") + " · " + match.Minute + "'",
                Theme.FB(8.2f), match.Pending != null ? Theme.Gold : running ? Theme.Green : Theme.Muted,
                new Rectangle(centerX - 90, y + 65, 180, 24));

            Rectangle pause = new Rectangle(centerX - 250, y + 84, 62, 16);
            Theme.Center(g, running ? "暂停" : "继续", Theme.F(7.2f), Theme.Muted, pause);
            AddHit("pause", pause, delegate { TogglePause(); });

            Rectangle speedRect = new Rectangle(centerX - 178, y + 82, 88, 20);
            Theme.Center(g, "速度 " + speed + "x", Theme.F(7.2f), Theme.Gold, speedRect);
            AddHit("speed", speedRect, delegate { speed = speed == 1 ? 2 : speed == 2 ? 4 : 1; });

            Rectangle subs = new Rectangle(centerX - 74, y + 82, 58, 20);
            Theme.Center(g, "换人 " + SaveTeamSide().SubsUsed + "/5", Theme.F(7.2f), Theme.Muted, subs);
            AddHit("subs-open", subs, delegate { OpenSubs(false, ""); });

            Rectangle tactics = new Rectangle(centerX + 2, y + 82, 74, 20);
            Theme.Center(g, "战术调整", Theme.F(7.2f), Theme.Muted, tactics);
            AddHit("tactics-open", tactics, delegate { showTactics = true; PauseForOverlay(); });

            Rectangle skip = new Rectangle(centerX + 92, y + 82, 62, 20);
            Theme.Center(g, "跳过", Theme.F(7.2f), Theme.Dim, skip);
            AddHit("skip", skip, QuickSim);

            int pitchWidth = (int)((width - 16) * 0.57);
            RenderPitch(g, x, y + 126, pitchWidth, 448);
            RenderCommentary(g, x + pitchWidth + 16, y + 126, width - pitchWidth - 16, 448);
            RenderStats(g, x, y + 592, width, 104);
        }

        private void RenderPitch(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Rectangle available = new Rectangle(x + 16, y + 46, width - 32, height - 62);
            Rectangle field = PitchRenderer.Fit(available);
            PitchRenderer.DrawField(g, field, home.PrimaryColor, away.PrimaryColor);

            List<Player> homeXI = match.Home.XI;
            List<Player> awayXI = match.Away.XI;
            PitchRenderer.DrawTeam(g, field, homeXI, match.Home.Tactics.Formation, true, home.PrimaryColor, home.SecondaryColor, false);
            PitchRenderer.DrawTeam(g, field, awayXI, match.Away.Tactics.Formation, false, away.PrimaryColor, away.SecondaryColor, false);

            Theme.Text(g, "2D 战术板 · 22 人", Theme.FB(9.8f), Theme.Ink, x + 18, y + 16);
            MatchEvent sceneEvent = match.Events.LastOrDefault(e => e.Scene != null);
            Theme.Right(g, sceneEvent != null ? EventLabel(sceneEvent) : "等待机会", Theme.F(7.4f), Theme.Dim,
                new Rectangle(x + width - 170, y + 16, 150, 20));

            if (sceneEvent != null && sceneEvent.Scene != null)
            {
                bool flip = sceneEvent.TeamId != home.Id;
                PitchRenderer.DrawScene(g, field, sceneEvent.Scene, sceneEvent.TeamId,
                    home.PrimaryColor, away.PrimaryColor, flip);
                Theme.Center(g, EventLabel(sceneEvent), Theme.FB(8.2f), Color.FromArgb(220, 255, 244, 215),
                    new Rectangle(field.X, field.Bottom + 3, field.Width, 20));
            }
        }

        private string EventLabel(MatchEvent ev)
        {
            if (ev.Type == "goal") return "进球";
            if (ev.Type == "save") return "扑救";
            if (ev.Type == "miss") return "射门偏出";
            if (ev.Type == "var") return "VAR 判罚";
            if (ev.Type == "setpiece") return "定位球";
            return "关键机会";
        }

        private void RenderCommentary(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "实况", Theme.FB(10.5f), Theme.Ink, x + 20, y + 16);
            Theme.Text(g, "文字解说 · 关键事件", Theme.F(7.2f), Theme.Dim, x + 20, y + 36);

            List<MatchEvent> events = match.Events.Where(e => !string.IsNullOrEmpty(e.Text)).ToList();
            int max = Math.Max(1, (height - 66) / 42);
            int start = Math.Max(0, events.Count - max);
            int rowY = y + 60;
            for (int i = start; i < events.Count; i++)
            {
                MatchEvent ev = events[i];
                bool latest = i == events.Count - 1;
                if (latest)
                    Theme.FillRounded(g, new Rectangle(x + 10, rowY - 3, width - 20, 38), 7, Color.FromArgb(34, 50, 78));
                Theme.Text(g, ev.Minute + "'", Theme.FB(7.6f), latest ? Theme.Gold : Theme.Dim, x + 18, rowY + 3);
                Color color = latest ? Theme.Ink : ev.Type == "goal" ? Theme.Gold : ev.Type == "red" ? Theme.Red : Theme.Muted;
                Theme.Text(g, TextUtil.Short(ev.Text, 34), Theme.F(8.0f), color, x + 50, rowY + 2);
                rowY += 42;
            }

            if (events.Count == 0)
                Theme.Text(g, "比赛还未开始。", Theme.F(8.4f), Theme.Dim, x + 20, y + 68);
        }

        private void RenderStats(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            MatchStats stats = match.Stats();
            Theme.Text(g, "数据", Theme.FB(9.2f), Theme.Ink, x + 18, y + 14);
            int col = width / 4;
            DrawStat(g, x + 18, y + 40, col - 16, "控球率", stats.PossessionHome + "%", (100 - stats.PossessionHome) + "%", stats.PossessionHome);
            DrawStat(g, x + 18 + col, y + 40, col - 16, "射门", stats.ShotsHome + "", stats.ShotsAway + "", stats.ShotsHome + stats.ShotsAway == 0 ? 50 : stats.ShotsHome * 100 / (stats.ShotsHome + stats.ShotsAway));
            DrawStat(g, x + 18 + col * 2, y + 40, col - 16, "射正", stats.OnTargetHome + "", stats.OnTargetAway + "", stats.OnTargetHome + stats.OnTargetAway == 0 ? 50 : stats.OnTargetHome * 100 / (stats.OnTargetHome + stats.OnTargetAway));
            double totalXg = stats.XgHome + stats.XgAway;
            DrawStat(g, x + 18 + col * 3, y + 40, col - 16, "xG", stats.XgHome.ToString("0.00"), stats.XgAway.ToString("0.00"), totalXg <= 0 ? 50 : (int)(stats.XgHome * 100 / totalXg));
        }

        private void DrawStat(Graphics g, int x, int y, int width, string label, string left, string right, int leftPercent)
        {
            Theme.Text(g, label, Theme.F(7.2f), Theme.Dim, x, y);
            Theme.Text(g, left, Theme.FB(9.2f), Theme.Ink, x, y + 18);
            Theme.Right(g, right, Theme.FB(9.2f), Theme.Ink, new Rectangle(x + width - 46, y + 18, 46, 20));
            Rectangle bar = new Rectangle(x, y + 42, width, 5);
            Theme.FillRounded(g, bar, 3, UiColor.Alpha(Theme.Blue, 70));
            int w = (int)(bar.Width * Math.Max(0, Math.Min(100, leftPercent)) / 100.0);
            Theme.FillRounded(g, new Rectangle(bar.X, bar.Y, Math.Max(2, w), bar.Height), 3, Theme.Gold);
        }

        /* ------------------------------------------------------------------ */
        /* 弹层                                                                */
        /* ------------------------------------------------------------------ */

        protected override void RenderFixed(Graphics g)
        {
            OverlayActive = showFulltime || showHalftime || match.Pending != null || showTactics || showLineupConfirm || showSubs || showScoutReport || showPreLineup || showInstructions;
            if (showInstructions) RenderInstructions(g);
            else if (showPreLineup) RenderPreLineup(g);
            else if (showScoutReport) RenderScoutReport(g);
            else if (showLineupConfirm) RenderLineupConfirm(g);
            else if (showFulltime) RenderFulltime(g);
            else if (showHalftime) RenderHalftime(g);
            else if (match.Pending != null) RenderDecision(g);
            else if (showSubs) RenderSubsOverlay(g);
            else if (showTactics) RenderTactics(g);
        }

        private bool ScanForInjury()
        {
            for (int i = injuryScanIndex; i < match.Events.Count; i++)
            {
                MatchEvent ev = match.Events[i];
                if (ev.Type != "injury" || ev.TeamId != App.Save.TeamId || string.IsNullOrEmpty(ev.PlayerId)) continue;
                SimSide side = SaveTeamSide();
                if (!side.XI.Any(p => p.Id == ev.PlayerId)) continue;
                injuryScanIndex = i + 1;
                OpenSubs(true, ev.PlayerId);
                App.ShowToast("严重受伤！必须立即换人");
                return true;
            }
            injuryScanIndex = match.Events.Count;
            return false;
        }

        private void OpenSubs(bool forced, string outId)
        {
            subsFromHalftime = showHalftime;
            if (subsFromHalftime) showHalftime = false;
            showSubs = true;
            forcedSub = forced;
            forcedOutId = forced ? outId : "";
            subOutId = outId;
            subInId = "";
            PauseForOverlay();
            Invalidate();
        }

        private void RenderSubsOverlay(Graphics g)
        {
            SimSide side = SaveTeamSide();
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 840;
            int height = 620;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, forcedSub ? Theme.Red : Theme.Blue, 1.2f);

            Theme.Text(g, forcedSub ? "INJURY SUBSTITUTION" : "SUBSTITUTIONS", Theme.FB(8.0f),
                forcedSub ? Theme.Red : Theme.Blue, x + 26, y + 22);
            Theme.Text(g, forcedSub ? "重伤换人" : "比赛中的换人", Theme.FB(18f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, forcedSub ? "球员无法继续，必须立即换下；死球状态下完成换人。" : "死球/暂停时调整；最多 5 人，换下后不能回场。改完一个可以接着改下一个，最后点完成。",
                Theme.F(8.2f), forcedSub ? Theme.Red : Theme.Muted, x + 26, y + 92);
            Theme.Right(g, "已用 " + side.SubsUsed + " / 5", Theme.FB(8.2f), Theme.Gold,
                new Rectangle(x + width - 150, y + 24, 120, 20));

            int colWidth = 370;
            Theme.Text(g, "换下（首发）", Theme.FB(8.8f), Theme.Muted, x + 26, y + 118);
            Theme.Text(g, "换上（替补）", Theme.FB(8.8f), Theme.Muted, x + 432, y + 118);
            int rowY = y + 144;
            for (int i = 0; i < side.XI.Count; i++)
            {
                Player player = side.XI[i];
                bool selected = subOutId == player.Id;
                Rectangle row = new Rectangle(x + 26, rowY, colWidth, 30);
                if (selected) Theme.FillRounded(g, row, 7, UiColor.Alpha(Theme.Red, 26));
                else if (Hover("subout-" + player.Id)) Theme.FillRounded(g, row, 7, Theme.Panel2);
                Theme.Position(g, new Rectangle(row.X + 8, row.Y + 6, 38, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 13), Theme.F(8.4f), player.Id == forcedOutId ? Theme.Red : Theme.Ink, row.X + 54, row.Y + 6);
                Theme.Text(g, "体能 " + ClubEngine.FitnessFor(App.Save, player), Theme.F(7.2f), Theme.Dim, row.X + 230, row.Y + 7);
                if (!forcedSub || player.Id == forcedOutId)
                {
                    string captured = player.Id;
                    AddHit("subout-" + player.Id, row, delegate { subOutId = captured; }, true);
                }
                rowY += 33;
            }

            rowY = y + 144;
            List<Player> bench = side.Bench.Where(p => !side.XI.Any(xp => xp.Id == p.Id) && !side.SubbedOff.Contains(p.Id)).ToList();
            for (int i = 0; i < bench.Count && i < 11; i++)
            {
                Player player = bench[i];
                bool selected = subInId == player.Id;
                Rectangle row = new Rectangle(x + 432, rowY, colWidth, 30);
                if (selected) Theme.FillRounded(g, row, 7, UiColor.Alpha(Theme.Green, 24));
                else if (Hover("subin-" + player.Id)) Theme.FillRounded(g, row, 7, Theme.Panel2);
                Theme.Position(g, new Rectangle(row.X + 8, row.Y + 6, 38, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 13), Theme.F(8.4f), Theme.Ink, row.X + 54, row.Y + 6);
                Player baseSub = World.Player(player.Id);
                Theme.Text(g, "体能 " + ClubEngine.FitnessFor(App.Save, player) + " · " +
                    (baseSub != null ? baseSub.Overall : player.Overall), Theme.F(7.2f), Theme.Dim, row.X + 230, row.Y + 7);
                string captured = player.Id;
                AddHit("subin-" + player.Id, row, delegate { subInId = captured; }, true);
                rowY += 33;
            }
            if (bench.Count == 0)
                Theme.Text(g, "替补席没有可用球员。", Theme.F(8.0f), Theme.Dim, x + 432, y + 142);

            Player outPlayer = side.XI.FirstOrDefault(p => p.Id == subOutId);
            Player inPlayer = bench.FirstOrDefault(p => p.Id == subInId);
            Theme.Text(g, (outPlayer != null ? outPlayer.Name : "选择换下球员") + "  →  " + (inPlayer != null ? inPlayer.Name : "选择换上球员"),
                Theme.FB(9.0f), Theme.Gold, x + 26, y + height - 82);
            Rectangle confirm = new Rectangle(x + width - 210, y + height - 94, 184, 40);
            bool canConfirm = outPlayer != null && inPlayer != null && side.SubsUsed < 5;
            Theme.Button(g, confirm, "确认换人", true, Hover("sub-confirm"), canConfirm);
            AddHit("sub-confirm", confirm, ConfirmSub, true);
            // 5 个名额用完时，重伤也只能继续少打一人；必须保留关闭入口，不能卡在弹层里。
            bool canClose = !forcedSub || side.SubsUsed >= 5 || bench.Count == 0;
            if (canClose)
            {
                Rectangle close = new Rectangle(x + width - 100, y + height - 46, 74, 28);
                Theme.GhostButton(g, close, "完成", Hover("sub-close"));
                AddHit("sub-close", close, delegate { CloseSubsPanel(true); }, true);
            }
        }

        private void ConfirmSub()
        {
            SimSide side = SaveTeamSide();
            if (string.IsNullOrEmpty(subOutId) || string.IsNullOrEmpty(subInId)) return;
            if (side.SubsUsed >= 5) { App.ShowToast("换人名额已用完"); return; }
            if (!match.ApplySubstitution(App.Save.TeamId, subOutId, subInId)) return;

            injuryScanIndex = match.Events.Count;
            BuildSuggestions();
            App.AutoSave();
            int used = side.SubsUsed;
            string done = "换人完成（已用 " + used + " / 5）";
            subOutId = "";
            subInId = "";

            // 重伤换人必须立刻回到比赛，名额用完也不再有下一次；其余情况留在面板里继续换。
            if (forcedSub || used >= 5)
            {
                App.ShowToast(done);
                CloseSubsPanel(true);
            }
            else
            {
                App.ShowToast(done + "，还能再换 " + (5 - used) + " 人");
            }
            Invalidate();
        }

        /// <summary>
        /// 关闭换人面板。resume=true 是玩家主动完成；false 用于 ESC（只关闭/暂停）。
        /// 45 分钟批次内处理完伤病后，必须补回中场界面。
        /// </summary>
        private void CloseSubsPanel(bool resume)
        {
            showSubs = false;
            forcedSub = false;
            forcedOutId = "";
            subOutId = "";
            subInId = "";
            if (subsFromHalftime)
            {
                showHalftime = true;
                subsFromHalftime = false;
                running = false;
                timer.Stop();
                BuildSuggestions();
                Invalidate();
                return;
            }
            if (match.Minute >= 45 && !halftimeShown && match.Minute < match.LastMinute)
            {
                halftimeShown = true;
                showHalftime = true;
                running = false;
                timer.Stop();
                BuildSuggestions();
                Invalidate();
                return;
            }
            if (match.Minute >= match.LastMinute && !match.Finished)
            {
                Finish();
                return;
            }
            if (resume)
            {
                running = true;
                timer.Start();
            }
            else
            {
                running = false;
                timer.Stop();
            }
            BuildSuggestions();
            Invalidate();
        }

        private double FamiliarityBoost()
        {
            return 0.98 + App.Save.TacticalFamiliarity / 100.0 * 0.04;
        }

        private void RenderInstructions(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 650;
            int height = 450;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Blue, 1.2f);
            Theme.Text(g, "MATCH INSTRUCTION · 针对性指令", Theme.FB(8.0f), Theme.Blue, x + 26, y + 22);
            Theme.Text(g, "针对对手的安排", Theme.FB(18f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, "开球前只能设置一条，会改变本场比赛的进攻/防守权重。", Theme.F(8.2f), Theme.Muted, x + 26, y + 96);

            string[][] options = {
                new string[] { "attack-left", "强攻左路", "传中权重 +12%，整体机会 +3%" },
                new string[] { "close-core", "限制核心", "对手禁区质量 -7%" },
                new string[] { "high-press", "高位逼抢", "机会 +5%，但防线风险 +2%" }
            };
            for (int i = 0; i < options.Length; i++)
            {
                Rectangle row = new Rectangle(x + 26, y + 128 + i * 66, width - 52, 56);
                bool active = instruction == options[i][0];
                Theme.FillRounded(g, row, 9, active ? UiColor.Alpha(Theme.Blue, 30) : Theme.Panel2);
                Theme.StrokeRounded(g, row, 9, active ? Theme.Blue : Theme.LineSoft, 1);
                Theme.Text(g, options[i][1], Theme.FB(9.6f), active ? Theme.Blue : Theme.Ink, row.X + 16, row.Y + 7);
                Theme.Text(g, options[i][2], Theme.F(7.4f), Theme.Muted, row.X + 16, row.Y + 30);
                string captured = options[i][0];
                AddHit("instruction-" + captured, row, delegate { ApplyInstruction(captured); }, true);
            }
            Rectangle close = new Rectangle(x + width - 100, y + height - 46, 74, 30);
            Theme.GhostButton(g, close, "关闭", Hover("close-instruction"));
            AddHit("close-instruction", close, delegate { showInstructions = false; }, true);
        }

        private void ApplyInstruction(string key)
        {
            match.ApplyInstruction(App.Save.TeamId, key);
            instruction = key;
            showInstructions = false;
            App.ShowToast("针对性指令已设置");
            Invalidate();
        }

        private void OpenPreLineup()
        {
            SimSide side = SaveTeamSide();
            preXi = side.XI.Select(p => p.Id).ToList();
            preBench = side.Bench
                .Where(p => !side.XI.Any(x => x.Id == p.Id) && !side.SubbedOff.Contains(p.Id))
                .Select(p => p.Id).ToList();
            preBenchOriginal = new List<string>(preBench);
            preSlotId = "";
            preChanges = 0;
            preOriginal = new List<string>(preXi);
            showPreLineup = true;
            Invalidate();
        }

        /// <summary>批量调整首发：先点首发位置，再点替补，可以连续换多人，最后一次确认。</summary>
        private void RenderPreLineup(Graphics g)
        {
            SimSide side = SaveTeamSide();
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 840;
            int height = 680;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            Theme.Text(g, "PRE-MATCH SQUAD", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "调整首发", Theme.FB(18f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, "先点一个首发位置，再点替补完成一次换人；可以连续换多人，最后统一确认。已调整 " + preChanges + " 人。",
                Theme.F(8.2f), Theme.Muted, x + 26, y + 92);

            int colWidth = 370;
            Theme.Text(g, "首发", Theme.FB(8.8f), Theme.Muted, x + 26, y + 118);
            Theme.Text(g, "替补", Theme.FB(8.8f), Theme.Muted, x + 432, y + 118);
            int rowY = y + 140;
            for (int i = 0; i < preXi.Count; i++)
            {
                Player player = side.Team.Players.FirstOrDefault(p => p.Id == preXi[i]);
                if (player == null) continue;
                bool selected = preSlotId == player.Id;
                bool changed = preOriginal.Count > i && preOriginal[i] != player.Id;
                Rectangle row = new Rectangle(x + 26, rowY, colWidth, 30);
                if (selected) Theme.FillRounded(g, row, 7, UiColor.Alpha(Theme.Gold, 30));
                else if (Hover("prexi-" + i)) Theme.FillRounded(g, row, 7, Theme.Panel2);
                Theme.Position(g, new Rectangle(row.X + 8, row.Y + 6, 38, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 13), Theme.F(8.4f), changed ? Theme.Gold : Theme.Ink, row.X + 54, row.Y + 6);
                Theme.Text(g, "体 " + ClubEngine.FitnessFor(App.Save, player) + " · 态 " +
                    ClubEngine.SharpnessFor(App.Save, player), Theme.F(6.5f), Theme.Dim, row.X + 186, row.Y + 8);
                if (changed) Theme.Right(g, "已调整", Theme.F(6.8f), Theme.Gold, new Rectangle(row.Right - 58, row.Y + 8, 52, 16));
                int captured = i;
                AddHit("prexi-" + i, row, delegate { preSlotId = preXi[captured]; }, true);
                rowY += 33;
            }

            rowY = y + 140;
            int shown = 0;
            for (int i = 0; i < preBench.Count && shown < 13; i++)
            {
                Player player = side.Team.Players.FirstOrDefault(p => p.Id == preBench[i]);
                if (player == null) continue;
                Rectangle row = new Rectangle(x + 432, rowY, colWidth, 30);
                if (Hover("prebench-" + i)) Theme.FillRounded(g, row, 7, Theme.Panel2);
                Theme.Position(g, new Rectangle(row.X + 8, row.Y + 6, 38, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 13), Theme.F(8.4f), Theme.Ink, row.X + 54, row.Y + 6);
                Player basePlayer = World.Player(player.Id);
                Theme.Text(g, "体能 " + ClubEngine.FitnessFor(App.Save, player) + " · " +
                    (basePlayer != null ? basePlayer.Overall : player.Overall),
                    Theme.F(6.5f), Theme.Dim, row.X + 210, row.Y + 7);
                int captured = i;
                AddHit("prebench-" + i, row, delegate { SwapPreLineup(preBench[captured]); }, true);
                rowY += 33;
                shown++;
            }
            if (preBench.Count == 0)
                Theme.Text(g, "替补席没有可用球员。", Theme.F(8.0f), Theme.Dim, x + 432, y + 140);

            Theme.Text(g, string.IsNullOrEmpty(preSlotId) ? "当前：未选择位置"
                : "当前选中：" + (side.Team.Players.FirstOrDefault(p => p.Id == preSlotId) != null
                    ? side.Team.Players.FirstOrDefault(p => p.Id == preSlotId).Name : "?"),
                Theme.FB(9.0f), Theme.Gold, x + 26, y + height - 84);
            Rectangle reset = new Rectangle(x + 26, y + height - 52, 120, 32);
            Theme.Button(g, reset, "撤销全部", false, Hover("pre-lineup-reset"), preChanges > 0);
            AddHit("pre-lineup-reset", reset, delegate { ResetPreLineup(); }, true);
            Rectangle confirm = new Rectangle(x + width - 214, y + height - 96, 188, 40);
            Theme.Button(g, confirm, preChanges > 0 ? "确认首发（" + preChanges + " 人）" : "确认首发", true,
                Hover("pre-lineup-confirm"), true);
            AddHit("pre-lineup-confirm", confirm, ConfirmPreLineup, true);
            Rectangle close = new Rectangle(x + width - 100, y + height - 48, 74, 28);
            Theme.GhostButton(g, close, "返回", Hover("pre-lineup-close"));
            AddHit("pre-lineup-close", close, delegate { showPreLineup = false; }, true);
        }

        private void SwapPreLineup(string benchId)
        {
            if (string.IsNullOrEmpty(preSlotId))
            {
                App.ShowToast("先点一个首发位置，再点替补");
                return;
            }
            int slot = preXi.IndexOf(preSlotId);
            int bench = preBench.IndexOf(benchId);
            if (slot < 0 || bench < 0) return;
            preBench[bench] = preXi[slot];
            preXi[slot] = benchId;
            preSlotId = benchId;
            preChanges++;
            Invalidate();
        }

        private void ResetPreLineup()
        {
            preXi = new List<string>(preOriginal);
            preBench = new List<string>(preBenchOriginal);
            preChanges = 0;
            preSlotId = "";
            Invalidate();
        }

        private void ConfirmPreLineup()
        {
            if (home.Id == App.Save.TeamId || away.Id == App.Save.TeamId) App.Save.Lineup = new List<string>(preXi);
            App.AutoSave();
            showPreLineup = false;
            RebuildMatch();
            App.ShowToast("首发已更新（调整 " + preChanges + " 人）");
        }

        private void RebuildMatch()
        {
            Tactics homeTactics = home.Id == App.Save.TeamId ? App.Save.Tactics.Clone() : Career.AiTactics(home, initialSeed);
            Tactics awayTactics = away.Id == App.Save.TeamId ? App.Save.Tactics.Clone() : Career.AiTactics(away, initialSeed + 17);
            List<string> homeLineup = ClubEngine.MatchLineup(App.Save, home, homeTactics, fixture.Date);
            List<string> awayLineup = ClubEngine.MatchLineup(App.Save, away, awayTactics, fixture.Date);
            Team simHome = ClubEngine.PrepareTeam(App.Save, home, fixture.Date);
            Team simAway = ClubEngine.PrepareTeam(App.Save, away, fixture.Date);
            match = new MatchState(simHome, simAway, homeTactics, awayTactics, homeLineup, awayLineup, initialSeed, true, App.Save.TeamId, App.Save.FanSupport);
            InitializeMatchFitness();
            match.Weather = Career.WeatherFor(fixture.Round, fixture.HomeId);
            match.Referee = Career.RefereeFor(fixture.Round, fixture.HomeId);
            match.ControlledMorale = App.Save.Morale;
            if (!cupMatch && !europeMatch && App.Save.ScoutMissionRound == fixture.Round && App.Save.ScoutAdopted)
                match.ControlledBoost = (App.Save.ScoutCorrect ? 1.05 : 0.97) * FamiliarityBoost();
            else match.ControlledBoost = FamiliarityBoost();
            if (instruction.Length > 0) match.ApplyInstruction(App.Save.TeamId, instruction);
            timer.Stop();
            running = false;
            showLineupConfirm = false;
            showSubs = false;
            showTactics = false;
            showFulltime = false;
            showHalftime = false;
            halftimeShown = false;
            phase = "pre";
            BuildSuggestions();
            Invalidate();
        }

        private void RenderScoutReport(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 680;
            int height = 410;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Blue, 1.2f);

            Theme.Text(g, "ANALYST REPORT · 赛前分析", Theme.FB(8.0f), Theme.Blue, x + 26, y + 22);
            Theme.Text(g, "分析组报告", Theme.FB(18f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, "目标：" + World.Team(App.Save.ScoutOpponent).Name + " · 可信度约 72% · 建议并非一定正确",
                Theme.F(8.2f), Theme.Muted, x + 26, y + 94);

            Rectangle advice = new Rectangle(x + 26, y + 128, width - 52, 92);
            Theme.FillRounded(g, advice, 9, Theme.Panel2);
            Theme.Text(g, "建议方案", Theme.F(7.6f), Theme.Dim, advice.X + 16, advice.Y + 14);
            Theme.Text(g, App.Save.ScoutAdvice, Theme.FB(16f), Theme.Gold, advice.X + 16, advice.Y + 36);
            Theme.Text(g, "采纳后，如果情报为真，会小幅提升球队进攻效率；如果是烟雾弹，可能拖累球队。",
                Theme.F(7.8f), Theme.Muted, advice.X + 16, advice.Y + 66);

            Theme.Text(g, "分析组不会告诉你哪条情报是真的。你可以采纳，也可以按自己的判断踢。",
                Theme.F(8.0f), Theme.Dim, x + 26, y + 246);
            Rectangle adopt = new Rectangle(x + 26, y + 276, (width - 62) / 2, 44);
            Theme.Button(g, adopt, App.Save.ScoutAdopted ? "已采纳 · 重新采纳" : "采纳建议", true, Hover("scout-adopt"), true);
            AddHit("scout-adopt", adopt, delegate
            {
                App.Save.ScoutAdopted = true;
                bool first = App.Save.ScoutTrustRound != fixture.Round;
                if (first)
                {
                    App.Save.ScoutTrustRound = fixture.Round;
                    LeagueLife.AdjustCoachTrust(App.Save, 3);
                }
                match.ControlledBoost = (App.Save.ScoutCorrect ? 1.05 : 0.97) * FamiliarityBoost();
                App.AutoSave();
                showScoutReport = false;
                App.ShowToast(first ? "已采纳分析组建议（教练组信任 +3）" : "已重新采纳分析组建议");
            }, true);
            Rectangle ignore = new Rectangle(x + 26 + (width - 62) / 2 + 10, y + 276, (width - 62) / 2, 44);
            Theme.Button(g, ignore, "不采纳", false, Hover("scout-ignore"), true);
            AddHit("scout-ignore", ignore, delegate
            {
                App.Save.ScoutAdopted = false;
                bool first = App.Save.ScoutTrustRound != fixture.Round;
                if (first)
                {
                    App.Save.ScoutTrustRound = fixture.Round;
                    LeagueLife.AdjustCoachTrust(App.Save, -2);
                }
                match.ControlledBoost = FamiliarityBoost();
                App.AutoSave();
                showScoutReport = false;
                App.ShowToast(first ? "没有采纳分析组建议（教练组信任 -2）" : "已改为不采纳分析组建议");
            }, true);
            Rectangle close = new Rectangle(x + width - 96, y + height - 46, 70, 30);
            Theme.GhostButton(g, close, "关闭", Hover("scout-close"));
            AddHit("scout-close", close, delegate { showScoutReport = false; }, true);
        }

        private void RenderLineupConfirm(Graphics g)
        {
            SimSide side = SaveTeamSide();
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(720, Width - 60);
            int height = 560;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            Theme.Text(g, "LINEUP CHECK · 首发确认", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "开球前最后检查", Theme.FB(18f), Theme.Ink, x + 26, y + 44);
            int totalFitness = 0;
            int low = 0;
            int unavailable = 0;
            foreach (Player player in side.XI)
            {
                int fitness = ClubEngine.FitnessFor(App.Save, player);
                totalFitness += fitness;
                if (fitness < 60) low++;
                if (!ClubEngine.Available(App.Save, player, fixture.Date)) unavailable++;
            }
            int average = side.XI.Count == 0 ? 0 : totalFitness / side.XI.Count;
            Theme.Text(g, "阵型 " + side.Tactics.Formation + " · 平均体能 " + average + " / 100" +
                (unavailable > 0 ? " · " + unavailable + " 人带伤" : "") +
                (low > 0 ? " · " + low + " 人体能偏低" : ""),
                Theme.F(8.2f), low > 0 || unavailable > 0 ? Theme.Red : Theme.Green, x + 26, y + 104);

            int rowY = y + 136;
            for (int i = 0; i < side.XI.Count; i++)
            {
                Player player = side.XI[i];
                string slot = i < Formations.Slots(side.Tactics.Formation).Length ? Formations.Slots(side.Tactics.Formation)[i] : player.Position;
                Theme.Position(g, new Rectangle(x + 26, rowY, 40, 19), slot);
                Theme.Text(g, TextUtil.Short(player.Name, 14), Theme.F(8.8f), Theme.Ink, x + 72, rowY + 1);
                int fitness = ClubEngine.FitnessFor(App.Save, player);
                Theme.Text(g, "体能 " + fitness, Theme.F(8.0f), fitness < 60 ? Theme.Red : Theme.Muted, x + 300, rowY + 1);
                Theme.Text(g, player.Position + " · 能力 " + player.Overall, Theme.F(7.4f), Theme.Dim, x + 390, rowY + 2);
                if (!ClubEngine.Available(App.Save, player, fixture.Date))
                    Theme.Text(g, ClubEngine.StatusLabel(App.Save, player, fixture.Date), Theme.F(7.4f), Theme.Red, x + 520, rowY + 2);
                rowY += 28;
            }

            Rectangle back = new Rectangle(x + 26, y + height - 58, 150, 38);
            Theme.Button(g, back, "返回调整", false, Hover("lineup-back"), true);
            AddHit("lineup-back", back, delegate { showLineupConfirm = false; }, true);
            Rectangle go = new Rectangle(x + width - 186, y + height - 58, 160, 38);
            Theme.Button(g, go, "确认开球", true, Hover("lineup-go"), true);
            AddHit("lineup-go", go, delegate { showLineupConfirm = false; StartLive(); }, true);
        }

        private SimSide SaveTeamSide()
        {
            return match.Home.Team.Id == App.Save.TeamId ? match.Home : match.Away;
        }

        private void RenderDecision(Graphics g)
        {
            PendingDecision pending = match.Pending;
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(650, Width - 60);
            int count = Math.Max(1, pending.Options.Count);
            int height = 236 + count * 74;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            string tag = pending.Type == "var" ? "VAR 复核"
                : pending.Type == "tired" ? "体能告急"
                : pending.Type == "card" ? "场上冲突"
                : pending.Side == "attack" ? "关键进攻" : "防守危机";
            Theme.Text(g, tag, Theme.FB(8.2f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, pending.Title, Theme.FB(16f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, pending.Subtitle, Theme.F(8.4f), Theme.Muted, x + 26, y + 76);

            string info;
            if (pending.Type == "shot")
                info = pending.ShooterName + " 起脚 · 预计 xG " + pending.Xg.ToString("0.00");
            else if (pending.Type == "tired")
            {
                int left = 5 - (match.Home.Team.Id == App.Save.TeamId ? match.Home.SubsUsed : match.Away.SubsUsed);
                info = pending.OutName + " → " + pending.InName + " · 还剩 " + Math.Max(0, left) + " 个换人名额";
            }
            else
                info = "本场剩余指挥 " + match.DecisionsLeft + " 次";
            Theme.Text(g, info, Theme.F(8.0f), Theme.Dim, x + 26, y + 98);

            for (int i = 0; i < pending.Options.Count; i++)
            {
                DecisionOption option = pending.Options[i];
                Rectangle box = new Rectangle(x + 26, y + 126 + i * 74, width - 52, 62);
                bool hover = Hover("decision-" + option.Key);
                Theme.FillRounded(g, box, 10, hover ? Theme.Panel3 : Theme.Panel2);
                Theme.StrokeRounded(g, box, 10, hover ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Text(g, option.Label, Theme.FB(9.8f), Theme.Ink, box.X + 16, box.Y + 10);
                Theme.Text(g, option.Hint, Theme.F(7.8f), Theme.Muted, box.X + 16, box.Y + 34);
                Theme.Right(g, "选择", Theme.F(7.4f), hover ? Theme.Gold : Theme.Dim,
                    new Rectangle(box.Right - 54, box.Y, 40, box.Height));
                string captured = option.Key;
                AddHit("decision-" + option.Key, box, delegate { ResolveDecision(captured); }, true);
            }
        }

        private void RenderHalftime(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(800, Width - 50);
            int height = 680;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Line, 1);

            Theme.Text(g, "HALF TIME · 第 45 分钟", Theme.FB(8.2f), Theme.Gold, x + 28, y + 22);
            Theme.Text(g, "半场调整", Theme.FB(20f), Theme.Ink, x + 28, y + 44);
            Theme.Text(g, home.Short + " " + match.Home.Goals + " - " + match.Away.Goals + " " + away.Short + " · 你有 5 个换人名额",
                Theme.F(9.0f), Theme.Muted, x + 28, y + 88);

            Theme.Text(g, "半场训话", Theme.FB(8.8f), Theme.Ink, x + 28, y + 124);
            string[][] talks = new string[][] {
                new string[] { "encourage", "鼓励", "进攻+4% 士气+4" },
                new string[] { "hairdryer", "训斥", "进攻+6% 对手+4%" },
                new string[] { "calm", "稳住", "对手-4% 士气+1" }
            };
            for (int i = 0; i < talks.Length; i++)
            {
                Rectangle button = new Rectangle(x + 28 + i * 154, y + 148, 142, 48);
                bool active = chosenTalk == talks[i][0];
                Theme.FillRounded(g, button, 9, active ? UiColor.Alpha(Theme.Gold, 36) : Theme.Panel2);
                Theme.StrokeRounded(g, button, 9, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, talks[i][1], Theme.FB(9.2f), active ? Theme.Gold : Theme.Ink, new Rectangle(button.X, button.Y + 6, button.Width, 20));
                Theme.Center(g, talks[i][2], Theme.F(6.8f), Theme.Muted, new Rectangle(button.X, button.Y + 27, button.Width, 16));
                string captured = talks[i][0];
                AddHit("talk-" + captured, button, delegate
                {
                    if (!string.IsNullOrEmpty(chosenTalk)) return;
                    chosenTalk = captured;
                    match.ApplyTalk(App.Save.TeamId, captured);
                    App.ShowToast("训话已生效");
                }, true);
            }

            Theme.Text(g, "半场战术", Theme.FB(8.8f), Theme.Ink, x + 28, y + 222);
            string[][] tactics = new string[][] {
                new string[] { "attack", "压上进攻", "压迫 80 · 防线 75" },
                new string[] { "hold", "稳守反击", "压迫 35 · 防线 35" },
                new string[] { "press", "高位逼抢", "压迫 85 · 节奏 70" }
            };
            for (int i = 0; i < tactics.Length; i++)
            {
                Rectangle button = new Rectangle(x + 28 + i * 244, y + 246, 228, 40);
                bool active = halftimeTactic == tactics[i][0];
                Theme.FillRounded(g, button, 8, active ? UiColor.Alpha(Theme.Blue, 32) : Theme.Panel2);
                Theme.StrokeRounded(g, button, 8, active ? Theme.Blue : Theme.LineSoft, 1);
                Theme.Center(g, tactics[i][1] + "  " + tactics[i][2], active ? Theme.FB(8.4f) : Theme.F(8.0f),
                    active ? Theme.Blue : Theme.Ink, button);
                string captured = tactics[i][0];
                AddHit("half-tactic-" + captured, button, delegate { ApplyHalftimeTactic(captured); }, true);
            }

            Theme.Text(g, "换人建议", Theme.FB(8.8f), Theme.Ink, x + 28, y + 304);
            Theme.Text(g, "点击换上 · 或使用完整换人 · 每队最多 5 人", Theme.F(7.2f), Theme.Dim, x + 112, y + 306);
            int rowY = y + 332;
            for (int i = 0; i < suggestions.Count; i++)
            {
                SubSuggestion suggestion = suggestions[i];
                Rectangle row = new Rectangle(x + 28, rowY, width - 56, 54);
                Theme.FillRounded(g, row, 8, Theme.Panel2);
                Theme.StrokeRounded(g, row, 8, Theme.LineSoft, 1);
                Theme.Position(g, new Rectangle(row.X + 12, row.Y + 17, 34, 20), suggestion.In.Position);
                Theme.Text(g, suggestion.In.Name, Theme.FB(9.0f), Theme.Ink, row.X + 58, row.Y + 8);
                Theme.Text(g, "替下 " + suggestion.Out.Name + " · " + suggestion.Slot, Theme.F(7.4f), Theme.Muted, row.X + 58, row.Y + 30);
                Theme.Right(g, "换上", Theme.FB(8.2f), Theme.Gold, new Rectangle(row.Right - 72, row.Y, 60, row.Height));
                AddHit("sub-" + i, row, delegate { MakeSubstitution(suggestion); }, true);
                rowY += 62;
            }

            if (suggestions.Count == 0)
                Theme.Text(g, "没有可用的换人建议（替补席已空或没有合适位置）。", Theme.F(8.0f), Theme.Dim, x + 28, rowY + 4);

            Theme.Text(g, "已用换人：" + SaveTeamSide().SubsUsed + " / 5", Theme.F(7.8f), Theme.Dim, x + 28, y + height - 82);
            Rectangle fullSubs = new Rectangle(x + 28, y + height - 96, 168, 40);
            Theme.Button(g, fullSubs, "完整换人", false, Hover("half-full-subs"), SaveTeamSide().SubsUsed < 5);
            AddHit("half-full-subs", fullSubs, delegate { OpenSubs(false, ""); }, true);
            Rectangle resume = new Rectangle(x + width - 202, y + height - 92, 174, 44);
            Theme.Button(g, resume, "继续下半场", true, Hover("resume-half"), true);
            AddHit("resume-half", resume, ContinueSecondHalf, true);
        }

        private void ApplyHalftimeTactic(string key)
        {
            Tactics tactics = App.Save.Tactics.Clone();
            if (key == "attack") { tactics.Pressing = 80; tactics.LineHeight = 75; tactics.Tempo = 72; tactics.Width = 62; }
            else if (key == "hold") { tactics.Pressing = 35; tactics.LineHeight = 35; tactics.Tempo = 42; tactics.Width = 46; }
            else { tactics.Pressing = 85; tactics.LineHeight = 65; tactics.Tempo = 70; tactics.Width = 56; }
            match.ChangeTactics(App.Save.TeamId, tactics);
            App.Save.Tactics = tactics;
            halftimeTactic = key;
            App.AutoSave();
            App.ShowToast("半场战术已调整");
            Invalidate();
        }

        private void MakeSubstitution(SubSuggestion suggestion)
        {
            if (match.ApplySubstitution(App.Save.TeamId, suggestion.Out.Id, suggestion.In.Id))
            {
                App.ShowToast(suggestion.In.Name + " 换下 " + suggestion.Out.Name);
                BuildSuggestions();
                Invalidate();
            }
        }

        private void BuildSuggestions()
        {
            suggestions.Clear();
            SimSide side = match.Home.Team.Id == App.Save.TeamId ? match.Home : match.Away;
            List<Player> bench = side.Bench.Where(p => !side.XI.Any(x => x.Id == p.Id) && !side.SubbedOff.Contains(p.Id))
                .OrderByDescending(p => p.Overall).ToList();
            foreach (Player incoming in bench)
            {
                if (suggestions.Count >= 3) break;
                Player outgoing = null;
                string slot = "";
                if (incoming.Position == "GK")
                {
                    outgoing = side.XI.FirstOrDefault(p => p.Position == "GK");
                    slot = "GK";
                }
                else
                {
                    int worstIndex = -1;
                    double worstScore = double.MaxValue;
                    string[] slots = Formations.Slots(side.Tactics.Formation);
                    for (int i = 0; i < side.XI.Count; i++)
                    {
                        if (side.XI[i].Position == "GK") continue;
                        string slotPos = i < slots.Length ? slots[i] : side.XI[i].Position;
                        double score = side.XI[i].Overall * Positions.Fit(slotPos, side.XI[i].Position);
                        if (score < worstScore) { worstScore = score; worstIndex = i; slot = slotPos; }
                    }
                    if (worstIndex >= 0) outgoing = side.XI[worstIndex];
                }
                if (outgoing == null) continue;
                if (suggestions.Any(s => s.Out.Id == outgoing.Id)) continue;
                suggestions.Add(new SubSuggestion { In = incoming, Out = outgoing, Slot = slot });
            }
        }

        private void RenderFulltime(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(780, Width - 50);
            int height = 620;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);

            Theme.Text(g, "FULL TIME · 第 " + match.LastMinute + " 分钟", Theme.FB(8.2f), Theme.Gold, x + 28, y + 22);
            Theme.Text(g, "全场结束", Theme.FB(20f), Theme.Ink, x + 28, y + 44);
            Theme.Center(g, home.Short + "  " + match.Home.Goals + " - " + match.Away.Goals + "  " + away.Short,
                Theme.FB(25f), Theme.Ink, new Rectangle(x, y + 98, width, 44));
            bool userHome = home.Id == App.Save.TeamId;
            int gf = userHome ? match.Home.Goals : match.Away.Goals;
            int ga = userHome ? match.Away.Goals : match.Home.Goals;
            string verdict = gf > ga ? "胜利" : gf == ga ? "平局" : "失利";
            if (cupMatch && CupEngine.NeedsReplay(fixture)) verdict = "平局 · 需要重赛";
            else if (cupMatch && fixture.Replay) verdict = "重赛" + (gf > ga ? "胜利" : gf == ga ? "平局" : "失利");
            Theme.Center(g, verdict + " · 第 " + fixture.Round + " 轮" + penaltyNote, Theme.FB(10f),
                gf > ga ? Theme.Green : gf == ga ? Theme.Gold : Theme.Red, new Rectangle(x, y + 144, width, 24));

            MatchStats stats = match.Stats();
            int col = (width - 56) / 4;
            DrawFinalStat(g, x + 28, y + 188, col, "射门", stats.ShotsHome, stats.ShotsAway);
            DrawFinalStat(g, x + 28 + col, y + 188, col, "射正", stats.OnTargetHome, stats.OnTargetAway);
            DrawFinalStat(g, x + 28 + col * 2, y + 188, col, "xG", stats.XgHome.ToString("0.00"), stats.XgAway.ToString("0.00"));
            DrawFinalStat(g, x + 28 + col * 3, y + 188, col, "控球", stats.PossessionHome + "%", (100 - stats.PossessionHome) + "%");

            Theme.Text(g, "本场最佳", Theme.FB(8.4f), Theme.Gold, x + 28, y + 278);
            MatchEvent goalEvent = match.Events.LastOrDefault(e => e.Type == "goal" && e.TeamId == App.Save.TeamId);
            Player best = goalEvent != null ? World.Player(goalEvent.PlayerId) : null;
            if (best == null)
            {
                SimSide side = match.Home.Team.Id == App.Save.TeamId ? match.Home : match.Away;
                best = side.XI.OrderByDescending(p => p.Overall).FirstOrDefault();
            }
            if (best != null)
            {
                Theme.Position(g, new Rectangle(x + 28, y + 302, 36, 22), best.Position);
                Theme.Text(g, best.Name, Theme.FB(11f), Theme.Ink, x + 74, y + 300);
                Theme.Text(g, best.TeamId == home.Id ? home.Short : away.Short, Theme.F(7.8f), Theme.Muted, x + 74, y + 322);
            }

            if (App.Save.Sacked)
                Theme.Text(g, "董事会已经决定解除你的职务。点击下方按钮接受解雇结果。",
                    Theme.F(9.0f), Theme.Red, x + 28, y + 366);
            else
                Theme.Text(g, cupMatch ? (CupEngine.NeedsReplay(fixture) ? "平局，杯赛将择日重赛（客场）。" : "杯赛结果已写入淘汰赛。") : europeMatch ? "比赛已计入欧冠联赛阶段积分榜。" : "比赛已计入积分榜。", Theme.F(8.0f), Theme.Dim, x + 28, y + 366);
            Theme.Text(g, "媒体：" + TextUtil.Short(postNews, 58), Theme.F(7.6f), Theme.Muted, x + 28, y + 386);
            Theme.Text(g, TextUtil.Short(postFan, 58), Theme.F(7.6f), Theme.Muted, x + 28, y + 404);
            Theme.Text(g, TextUtil.Short(postPundit, 58), Theme.F(7.6f), Theme.Muted, x + 28, y + 422);
            if (!string.IsNullOrEmpty(postRival))
                Theme.Text(g, TextUtil.Short(postRival, 58), Theme.F(7.6f), Theme.Dim, x + 28, y + 440);

            Rectangle homeButton = new Rectangle(x + 28, y + height - 72, 170, 44);
            Theme.Button(g, homeButton, App.Save.Sacked ? "接受解雇" : "返回主页", true, Hover("full-home"), true);
            AddHit("full-home", homeButton, delegate { if (App.Save.Sacked) App.ShowFired(); else App.ShowHome(); }, true);

            if (!App.Save.Sacked)
            {
                Rectangle tableButton = new Rectangle(x + 210, y + height - 72, 140, 44);
                Theme.Button(g, tableButton, "查看积分榜", false, Hover("full-table"), true);
                AddHit("full-table", tableButton, delegate { App.ShowTable(); }, true);

                Rectangle newsButton = new Rectangle(x + 362, y + height - 72, 140, 44);
                Theme.Button(g, newsButton, "查看新闻", false, Hover("full-news"), true);
                AddHit("full-news", newsButton, delegate { App.ShowNews(); }, true);
            }

            Theme.Text(g, "存档已自动保存", Theme.F(7.4f), Theme.Dim, x + width - 130, y + height - 54);
        }

        private void DrawFinalStat(Graphics g, int x, int y, int width, string label, object homeValue, object awayValue)
        {
            Theme.Text(g, label, Theme.F(7.4f), Theme.Dim, x, y);
            Theme.Text(g, homeValue + " - " + awayValue, Theme.FB(10.5f), Theme.Ink, x, y + 20);
        }

        private void RenderTactics(Graphics g)
        {
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = Math.Min(680, Width - 60);
            int height = 390;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Line, 1);

            Theme.Text(g, "临场战术", Theme.FB(17f), Theme.Ink, x + 26, y + 22);
            Theme.Text(g, "调整会立即影响当前比赛，也会保留到下一场。", Theme.F(8.2f), Theme.Muted, x + 26, y + 52);

            string[] names = { "高位逼抢", "稳守反击", "控球渗透", "两翼齐飞" };
            string[] descs = { "压迫 82 · 防线 70", "防线 35 · 长传", "节奏 38 · 短传", "宽度 82 · 传中" };
            for (int i = 0; i < 4; i++)
            {
                Rectangle option = new Rectangle(x + 26 + (i % 2) * 300, y + 84 + (i / 2) * 86, 286, 72);
                bool hover = Hover("live-preset-" + i);
                Theme.FillRounded(g, option, 10, hover ? Theme.Panel3 : Theme.Panel2);
                Theme.StrokeRounded(g, option, 10, hover ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Text(g, names[i], Theme.FB(10f), Theme.Ink, option.X + 16, option.Y + 12);
                Theme.Text(g, descs[i], Theme.F(7.6f), Theme.Muted, option.X + 16, option.Y + 38);
                int captured = i;
                AddHit("live-preset-" + i, option, delegate { ApplyLivePreset(captured); }, true);
            }

            Rectangle close = new Rectangle(x + width - 104, y + height - 52, 78, 34);
            Theme.GhostButton(g, close, "取消", Hover("live-close"));
            AddHit("live-close", close, delegate { showTactics = false; if (phase == "live" && !showFulltime) { running = true; timer.Start(); } }, true);
        }

        private void ApplyLivePreset(int index)
        {
            Tactics t = App.Save.Tactics.Clone();
            if (index == 0) { t.Formation = "4-3-3"; t.Pressing = 82; t.LineHeight = 70; t.Tempo = 72; t.Width = 60; t.Passing = "short"; }
            else if (index == 1) { t.Formation = "4-4-2"; t.Pressing = 42; t.LineHeight = 35; t.Tempo = 62; t.Width = 55; t.Passing = "long"; }
            else if (index == 2) { t.Formation = "4-2-3-1"; t.Pressing = 55; t.LineHeight = 50; t.Tempo = 38; t.Width = 45; t.Passing = "short"; }
            else { t.Formation = "4-3-3"; t.Pressing = 60; t.LineHeight = 55; t.Tempo = 58; t.Width = 82; t.Passing = "mixed"; }
            App.Save.Tactics = t;
            match.ChangeTactics(App.Save.TeamId, t);
            App.AutoSave();
            showTactics = false;
            if (phase == "live") { running = true; timer.Start(); }
            App.ShowToast("已切换临场战术");
            Invalidate();
        }
    }
}
