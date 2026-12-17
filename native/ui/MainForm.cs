using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class MainForm : Form
    {
        public const int SidebarWidth = 232;
        public const int TopHeight = 68;

        public World World;
        public SaveGame Save;
        public string AccountName;
        public bool SwitchAccountRequested;

        private readonly Control contentHost;
        private AppView current;
        private double appliedUiScale;
        private string activeNav = "home";
        private string pageTitle = "主页";
        private string pageSubtitle = "";
        private string hoverNav = "";
        private Label toast;
        private Timer toastTimer;
        private readonly string[] navKeys = { "home", "squad", "transfer", "youth", "office", "table", "fixtures", "europe", "cup", "news", "match", "settings" };
        private readonly string[] navLabels = { "主页", "球队", "转会", "青训", "办公室", "积分榜", "赛程", "欧冠", "杯赛", "新闻", "比赛中心", "设置" };
        private readonly string[] navIcons = { "⌂", "◉", "⇄", "★", "✉", "▤", "▦", "♛", "♜", "✎", "▶", "⚙" };

        public MainForm(World world, SaveGame save, string accountName = "教练")
        {
            World = world;
            Save = save;
            AccountName = string.IsNullOrEmpty(accountName) ? "教练" : accountName;
            if (Save != null) ClubEngine.InitializeCareer(World, Save);
            Text = "五大联赛经理 2026-27";
            appliedUiScale = AppSettings.UiScale;
            Rectangle startupArea = PrimaryWorkingArea();
            Width = Math.Min((int)Math.Round(1420 * appliedUiScale), Math.Max(800, startupArea.Width));
            Height = Math.Min((int)Math.Round(920 * appliedUiScale), Math.Max(600, startupArea.Height));
            MinimumSize = new Size(Math.Min((int)Math.Round(1120 * appliedUiScale), Math.Max(800, startupArea.Width)),
                Math.Min((int)Math.Round(720 * appliedUiScale), Math.Max(600, startupArea.Height)));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScroll = false;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            contentHost = new Control();
            contentHost.BackColor = Theme.Bg;
            contentHost.Location = new Point(SidebarWidth, TopHeight);
            contentHost.Size = new Size(Width - SidebarWidth, Height - TopHeight);
            contentHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(contentHost);

            toast = new Label();
            toast.AutoSize = false;
            toast.Size = new Size(250, 42);
            toast.TextAlign = ContentAlignment.MiddleCenter;
            toast.BackColor = Theme.Panel3;
            toast.ForeColor = Theme.Ink;
            toast.Font = Theme.FB(9.2f);
            toast.Visible = false;
            toast.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(toast);
            toast.BringToFront();

            toastTimer = new Timer();
            toastTimer.Interval = 2600;
            toastTimer.Tick += delegate { toast.Visible = false; toastTimer.Stop(); };

            Resize += delegate { LayoutShell(); Invalidate(); };
            KeyDown += OnKeyDown;
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!ConfirmLeaveLiveMatch("close")) { e.Cancel = true; return; }
                if (Save != null) AutoSave();
            };
            LayoutShell();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            TryDarkTitleBar();
            if (Save != null) ShowHome();
            else ShowStart();
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private void TryDarkTitleBar()
        {
            try
            {
                int enabled = 1;
                DwmSetWindowAttribute(Handle, 20, ref enabled, 4);
                DwmSetWindowAttribute(Handle, 19, ref enabled, 4);
                int caption = ColorTranslator.ToWin32(Color.FromArgb(9, 15, 27));
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);
                int border = ColorTranslator.ToWin32(Color.FromArgb(9, 15, 27));
                DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch { }
        }

        private static Rectangle PrimaryWorkingArea()
        {
            try
            {
                Screen screen = Screen.PrimaryScreen;
                if (screen != null) return screen.WorkingArea;
            }
            catch { }
            return new Rectangle(0, 0, 1920, 1080);
        }

        private int UiWidth { get { return (int)Math.Round(ClientSize.Width / AppSettings.UiScale); } }
        private int UiHeight { get { return (int)Math.Round(ClientSize.Height / AppSettings.UiScale); } }

        private void LayoutShell()
        {
            double scale = AppSettings.UiScale;
            int sidebar = (int)Math.Round(SidebarWidth * scale);
            int top = (int)Math.Round(TopHeight * scale);
            contentHost.Location = new Point(sidebar, top);
            contentHost.Size = new Size(Math.Max(10, ClientSize.Width - sidebar), Math.Max(10, ClientSize.Height - top));
            toast.Font = Theme.FB((float)(9.2 * scale));
            toast.Size = new Size((int)Math.Round(250 * scale), (int)Math.Round(42 * scale));
            toast.Location = new Point(ClientSize.Width - toast.Width - (int)Math.Round(28 * scale),
                ClientSize.Height - toast.Height - (int)Math.Round(24 * scale));
        }

        public void ApplyUiScale()
        {
            double next = AppSettings.UiScale;
            double previous = appliedUiScale;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min((int)Math.Round(1120 * next), area.Width),
                Math.Min((int)Math.Round(720 * next), area.Height));

            // 缩放时按比例调整普通窗口，保持可用布局空间；最大化窗口保持全屏。
            if (WindowState == FormWindowState.Normal && Math.Abs(next - previous) > 0.0001 && previous > 0)
            {
                int newWidth = (int)Math.Round(Width * next / previous);
                int newHeight = (int)Math.Round(Height * next / previous);
                newWidth = Math.Min(Math.Max(newWidth, MinimumSize.Width), area.Width);
                newHeight = Math.Min(Math.Max(newHeight, MinimumSize.Height), area.Height);
                int centerX = Left + Width / 2;
                int centerY = Top + Height / 2;
                Size = new Size(newWidth, newHeight);
                int left = Math.Max(area.Left, Math.Min(centerX - Width / 2, area.Right - Width));
                int top = Math.Max(area.Top, Math.Min(centerY - Height / 2, area.Bottom - Height));
                Location = new Point(left, top);
            }
            if (Width < MinimumSize.Width) Width = MinimumSize.Width;
            if (Height < MinimumSize.Height) Height = MinimumSize.Height;
            appliedUiScale = next;
            LayoutShell();
            if (current != null)
            {
                current.ResetScroll();
                current.Invalidate();
            }
            Invalidate();
        }

        private void ChangeUiScale(int delta)
        {
            SetUiScale(AppSettings.ScaleIndex + delta);
        }

        private void SetUiScale(int index)
        {
            int next = AppSettings.Clamp(index);
            if (next == AppSettings.ScaleIndex) return;
            AppSettings.SetScaleIndex(next);
            AppSettings.Save();
            ApplyUiScale();
            ShowToast("界面缩放：" + AppSettings.ScaleNames[next] + " " + AppSettings.ScaleTags[next]);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5) SaveCareer(false);
            if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add))
            {
                ChangeUiScale(1);
                e.Handled = true;
            }
            if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract))
            {
                ChangeUiScale(-1);
                e.Handled = true;
            }
            if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0))
            {
                SetUiScale(1);
                e.Handled = true;
            }
            if (e.KeyCode == Keys.Escape && current is MatchView)
                ((MatchView)current).TogglePause();
        }

        /* ------------------------------------------------------------------ */
        /* 导航                                                                */
        /* ------------------------------------------------------------------ */

        /// <summary>
        /// 直播中不能直接跳走：确认后由助教接管剩余比赛并结算，避免重进比赛无成本重踢。
        /// </summary>
        private bool ConfirmLeaveLiveMatch(string targetKey)
        {
            MatchView view = current as MatchView;
            if (view == null || !view.IsLive) return true;
            if (targetKey == "match") return false;
            // MessageBox 是模态窗口，直播计时器必须停住，否则玩家思考时会偷偷跑完比赛。
            bool wasRunning = view.PauseForModal();
            string message = targetKey == "close"
                ? "比赛正在进行。退出游戏前，剩余比赛将由助教接管并自动结算，无法重踢。确定退出？"
                : "比赛正在进行。离开后剩余比赛将由助教接管并自动结算，无法重踢。确定离开？";
            DialogResult answer = MessageBox.Show(this, message, "离开比赛",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                if (wasRunning) view.ResumeFromModal();
                return false;
            }
            view.AbandonForNavigation();
            return true;
        }

        public void Navigate(string key)
        {
            if (Save != null && Save.Sacked && key != "start" && key != "settings")
            {
                ShowFired();
                return;
            }
            if (!ConfirmLeaveLiveMatch(key)) return;
            switch (key)
            {
                case "home": ShowHome(); break;
                case "squad": ShowSquad("squad"); break;
                case "transfer": ShowTransfer("market"); break;
                case "youth": ShowYouth(); break;
                case "office": ShowOffice("board"); break;
                case "table": ShowTable(); break;
                case "fixtures": ShowFixtures(); break;
                case "europe": ShowEurope(); break;
                case "cup": ShowCup(); break;
                case "news": ShowNews(); break;
                case "match": ShowMatch(); break;
                case "settings": ShowSettings(); break;
                case "start": ShowStart(); break;
                default: ShowHome(); break;
            }
        }

        public void ShowStart()
        {
            SetView(new StartView(this), "选择球队", "五大联赛 · 96 支球队 · 2026/27 赛季", "start");
        }

        public void ShowFired()
        {
            if (Save == null) { ShowStart(); return; }
            SetView(new FiredView(this), "教练席", "合同已终止", "start");
        }

        private bool RedirectIfSacked()
        {
            if (Save == null || !Save.Sacked) return false;
            ShowFired();
            return true;
        }

        /// <summary>下一场正式比赛：联赛、杯赛、欧冠按日期统一排序。</summary>
        public UserMatchInfo NextMatch()
        {
            if (Save == null) return null;
            return Career.NextUserMatch(World, Save);
        }

        public void ShowHome()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new HomeView(this), "教练席", "", "home");
        }

        public void ShowSquad(string tab)
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new SquadView(this, tab), "球队", "", "squad");
        }

        public void ShowTransfer(string tab)
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new TransferView(this, tab), "转会与合同", "", "transfer");
        }

        public void ShowYouth()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new YouthView(this), "青训营", "", "youth");
        }

        public void ShowOffice(string tab)
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new OfficeView(this, tab), "办公室", "", "office");
        }

        public void ShowTable()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new TableView(this), "积分榜", "", "table");
        }

        public void ShowFixtures()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new FixturesView(this), "赛程", "", "fixtures");
        }

        public void ShowEurope()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new EuropeView(this), "欧冠", "", "europe");
        }

        public void ShowCup()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new CupView(this), "杯赛", "", "cup");
        }

        /// <summary>只有这一项赛事确实是全局下一场时才允许进入，防止跳过更早的比赛。</summary>
        private bool RequireNextFixture(bool cup, bool europe, out Fixture fixture)
        {
            fixture = null;
            UserMatchInfo next = NextMatch();
            if (next == null)
            {
                ShowToast("本赛季比赛已全部结束");
                return false;
            }
            if ((cup && next.IsCup) || (europe && next.IsEurope))
            {
                fixture = next.Fixture;
                return true;
            }
            ShowToast("下一场是 " + next.Competition + " · " + next.Stage + "，请先完成更早的比赛");
            return false;
        }

        public void ShowCupMatch()
        {
            if (Save == null || Save.Cup == null) return;
            if (RedirectIfSacked()) return;
            Fixture fixture;
            if (!RequireNextFixture(true, false, out fixture)) return;
            SetView(new MatchView(this, fixture, false, true), "杯赛比赛", "", "cup");
        }

        public void QuickCupMatch()
        {
            if (Save == null || Save.Cup == null) return;
            if (RedirectIfSacked()) return;
            Fixture fixture;
            if (!RequireNextFixture(true, false, out fixture)) return;
            Team home = World.Team(fixture.HomeId);
            Team away = World.Team(fixture.AwayId);
            int seed = Career.SeedFor(Save, 900 + fixture.Round, fixture.HomeId, fixture.AwayId);
            Tactics homeTactics = home.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(home, seed);
            Tactics awayTactics = away.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(away, seed + 17);
            MatchResultData result = Career.PlayQuick(World, ClubEngine.PrepareTeam(Save, home, fixture.Date),
                ClubEngine.PrepareTeam(Save, away, fixture.Date),
                homeTactics, awayTactics, seed,
                ClubEngine.MatchLineup(Save, home, homeTactics, fixture.Date),
                ClubEngine.MatchLineup(Save, away, awayTactics, fixture.Date), Save.FanSupport, Save.Morale);
            ApplyCupResult(fixture, result);
            ShowCup();
            if (!Save.Sacked) ShowToast("杯赛已结束");
        }

        public void ApplyCupResult(Fixture fixture, MatchResultData result)
        {
            CupEngine.ApplyUserResult(World, Save, fixture, result);
            Storage.Save(Save);
        }

        public void ShowNews()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            SetView(new NewsView(this), "新闻", "", "news");
        }

        public void ShowSettings()
        {
            SetView(new SettingsView(this), "设置", "", "settings");
        }

        public void ShowEuropeMatch()
        {
            if (Save == null || Save.Europe == null) return;
            if (RedirectIfSacked()) return;
            Fixture fixture;
            if (!RequireNextFixture(false, true, out fixture)) return;
            SetView(new MatchView(this, fixture, true), "欧冠比赛", "", "europe");
        }

        public void QuickEuropeMatch()
        {
            if (Save == null || Save.Europe == null) return;
            if (RedirectIfSacked()) return;
            Fixture fixture;
            if (!RequireNextFixture(false, true, out fixture)) return;
            Team home = World.Team(fixture.HomeId);
            Team away = World.Team(fixture.AwayId);
            int seed = Career.SeedFor(Save, 700 + fixture.Round, fixture.HomeId, fixture.AwayId);
            Tactics homeTactics = home.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(home, seed);
            Tactics awayTactics = away.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(away, seed + 17);
            Team simHome = ClubEngine.PrepareTeam(Save, home, fixture.Date);
            Team simAway = ClubEngine.PrepareTeam(Save, away, fixture.Date);
            MatchResultData result = Career.PlayQuick(World, simHome, simAway, homeTactics, awayTactics, seed,
                ClubEngine.MatchLineup(Save, home, homeTactics, fixture.Date),
                ClubEngine.MatchLineup(Save, away, awayTactics, fixture.Date), Save.FanSupport, Save.Morale);
            ApplyEuropeResult(fixture, result);
            ShowEurope();
            if (!Save.Sacked) ShowToast("欧冠第 " + fixture.Round + " 轮已结束");
        }

        public void ApplyEuropeResult(Fixture fixture, MatchResultData result)
        {
            EuropeEngine.ApplyUserResult(World, Save, fixture, result);
            ClubEngine.AfterRound(World, Save, result, fixture);
            Storage.Save(Save);
        }

        public void ShowMatch()
        {
            if (Save == null) { ShowStart(); return; }
            if (RedirectIfSacked()) return;
            UserMatchInfo next = NextMatch();
            if (next == null)
            {
                ShowToast("本赛季比赛已全部结束");
                ShowHome();
                return;
            }
            if (next.IsCup) { ShowCupMatch(); return; }
            if (next.IsEurope) { ShowEuropeMatch(); return; }
            SetView(new MatchView(this, next.Fixture), "比赛中心", "", "match");
        }

        private void SetView(AppView view, string title, string subtitle, string nav)
        {
            if (current != null)
            {
                current.OnLeave();
                contentHost.Controls.Remove(current);
                current.Dispose();
            }
            current = view;
            pageTitle = title;
            pageSubtitle = subtitle;
            activeNav = nav;
            contentHost.Controls.Add(view);
            view.BringToFront();
            view.OnEnter();
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 生涯操作                                                            */
        /* ------------------------------------------------------------------ */

        public void StartCareer(Team team)
        {
            if (Save != null)
            {
                DialogResult answer = MessageBox.Show(this,
                    "开始新生涯会覆盖当前存档，确定吗？", "开始新生涯",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;
            }
            World = Data.LoadWorld();
            Save = Career.NewCareer(World, team.LeagueId, team.Id);
            Storage.Save(Save);
            ShowHome();
            ShowToast("已接手 " + team.Name);
        }

        public void ContinueCareer()
        {
            if (Save == null) Save = Storage.Load();
            if (Save == null) { ShowToast("没有找到存档"); return; }
            ShowHome();
        }

        public bool HasSave { get { return Save != null || Storage.HasSave(); } }

        public AppView CurrentView { get { return current; } }

        public void SaveCareer(bool silent)
        {
            if (Save == null) return;
            try
            {
                Storage.Save(Save);
                if (!silent) ShowToast("进度已保存");
            }
            catch (Exception error)
            {
                ShowToast("保存失败：" + error.Message);
            }
        }

        public void ShowSaveSlots()
        {
            if (Save == null) return;
            MatchView live = current as MatchView;
            bool paused = live != null && live.PauseForModal();
            try
            {
                using (SaveSlotForm form = new SaveSlotForm(World, Save))
                {
                    if (form.ShowDialog(this) != DialogResult.OK || form.LoadSlot == 0) return;
                    SaveGame loaded = Storage.LoadSlot(form.LoadSlot);
                    if (loaded == null) { ShowToast("存档槽读取失败"); return; }
                    World = Data.LoadWorld();
                    ClubEngine.ApplyWorld(World, loaded);
                    Save = loaded;
                    Storage.Save(Save);
                    ShowHome();
                    ShowToast("已读取槽位 " + form.LoadSlot);
                }
            }
            finally
            {
                if (paused && current == live) live.ResumeFromModal();
            }
        }

        /// <summary>打开帮助前暂停直播计时，关闭后只在原比赛仍处于暂停前状态时恢复。</summary>
        public void ShowHelp()
        {
            MatchView live = current as MatchView;
            bool paused = live != null && live.PauseForModal();
            try
            {
                using (HelpForm form = new HelpForm())
                    form.ShowDialog(this);
            }
            finally
            {
                if (paused && current == live) live.ResumeFromModal();
            }
        }

        public void AutoSave()
        {
            if (Save == null) return;
            try { Storage.Save(Save); }
            catch { }
        }

        public void SendScout()
        {
            if (Save == null) return;
            UserMatchInfo next = NextMatch();
            if (next == null || !next.IsLeague)
            {
                ShowToast("分析组只针对下一场联赛");
                return;
            }
            string result = ClubEngine.SendScout(World, Save);
            Storage.Save(Save);
            ShowHome();
            ShowToast(result);
        }

        /// <summary>按统一赛程顺序快速模拟下一场正式比赛（联赛、杯赛或欧冠）。</summary>
        public void QuickPlayNextMatch()
        {
            if (Save == null) return;
            if (RedirectIfSacked()) return;
            UserMatchInfo next = NextMatch();
            if (next == null) { ShowToast("赛季已结束"); return; }
            if (next.IsCup) { QuickCupMatch(); return; }
            if (next.IsEurope) { QuickEuropeMatch(); return; }
            QuickPlayLeagueFixture(next.Fixture);
        }

        private void QuickPlayLeagueFixture(Fixture fixture)
        {
            if (fixture == null) { ShowToast("赛季已结束"); return; }
            Team home = World.Team(fixture.HomeId);
            Team away = World.Team(fixture.AwayId);
            int seed = Career.SeedFor(Save, fixture.Round, fixture.HomeId, fixture.AwayId);
            Tactics homeTactics = home.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(home, seed);
            Tactics awayTactics = away.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(away, seed + 17);
            Team simHome = ClubEngine.PrepareTeam(Save, home, fixture.Date);
            Team simAway = ClubEngine.PrepareTeam(Save, away, fixture.Date);
            MatchResultData result = Career.PlayQuick(World, simHome, simAway, homeTactics, awayTactics, seed,
                ClubEngine.MatchLineup(Save, home, homeTactics, fixture.Date),
                ClubEngine.MatchLineup(Save, away, awayTactics, fixture.Date),
                Save.FanSupport, Save.Morale);
            ApplyMatchResult(fixture, result);
            ShowHome();
            if (!Save.Sacked)
                ShowToast("第 " + fixture.Round + " 轮已结束" +
                    (Save.UnreadEvents > 0 ? " · 新动态 " + Save.UnreadEvents + " 条" : ""));
        }

        /// <summary>测试/快进用：只推进下一轮联赛，不自动补踢杯赛和欧冠。</summary>
        public void QuickPlayCurrentRound()
        {
            if (Save == null) return;
            if (RedirectIfSacked()) return;
            QuickPlayLeagueFixture(Career.NextUserFixture(Save));
        }

        public void ApplyMatchResult(Fixture fixture, MatchResultData result)
        {
            if (fixture.Played) return;
            Career.SimulateRound(World, Save, result, fixture);
            if (Career.SeasonComplete(Save))
            {
                int position = Career.UserPosition(World, Save);
                string grade = Career.SeasonGrade(World, Save);
                string label = Career.SeasonFullyComplete(Save) ? "赛季结束" : "联赛结束";
                Save.News.Insert(0, label + "：第 " + position + " 名 · " + grade + "。");
                if (!Save.Sacked)
                {
                    if (grade == "达标" || grade == "超预期")
                    {
                        Save.Budget += 35;
                        Save.Confidence = Math.Min(100, Save.Confidence + 6);
                    }
                    else if (grade == "未达标")
                    {
                        Save.Confidence = Math.Max(0, Save.Confidence - 12);
                    }
                }
            }
            if (!Save.Sacked)
                ClubEngine.CheckBoardDismissal(World, Save, "赛季目标未达成导致董事会失去信任", Save.CurrentDate);
            Career.RefreshPhase(Save);
            Storage.Save(Save);
        }

        public void StartNextSeason()
        {
            if (Save == null) return;
            if (Save.Sacked) { ShowFired(); return; }
            if (!Career.SeasonFullyComplete(Save))
            {
                ShowToast("杯赛或欧冠还没踢完，先继续或模拟剩余赛事");
                ShowHome();
                return;
            }
            if (!Career.StartNextSeason(World, Save))
            {
                if (Save.Sacked) ShowFired();
                return;
            }
            Storage.Save(Save);
            if (Save.Sacked) { ShowFired(); return; }
            ShowHome();
            ShowToast("新赛季开始");
        }

        /// <summary>联赛结束后，把玩家尚未踢完的杯赛和欧冠快速模拟到冠军产生。</summary>
        public void SimulateRemainingCompetitions()
        {
            if (Save == null) return;
            if (RedirectIfSacked()) return;
            int guard = 0;
            while (guard++ < 30 && !Save.Sacked && Save.Cup != null && Save.Cup.Active && !Save.Cup.Finished)
            {
                Fixture fixture = CupEngine.UserFixture(World, Save);
                if (fixture == null) break;
                Team home = World.Team(fixture.HomeId);
                Team away = World.Team(fixture.AwayId);
                int seed = Career.SeedFor(Save, 900 + fixture.Round, fixture.HomeId, fixture.AwayId);
                Tactics homeTactics = home.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(home, seed);
                Tactics awayTactics = away.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(away, seed + 17);
                MatchResultData result = Career.PlayQuick(World, ClubEngine.PrepareTeam(Save, home, fixture.Date),
                    ClubEngine.PrepareTeam(Save, away, fixture.Date),
                    homeTactics, awayTactics, seed,
                    ClubEngine.MatchLineup(Save, home, homeTactics, fixture.Date),
                    ClubEngine.MatchLineup(Save, away, awayTactics, fixture.Date), Save.FanSupport, Save.Morale);
                CupEngine.ApplyUserResult(World, Save, fixture, result);
                if (Save.Sacked) break;
            }
            guard = 0;
            while (guard++ < 50 && !Save.Sacked && Save.Europe != null && Save.Europe.Active && !Save.Europe.Finished)
            {
                Fixture fixture = EuropeEngine.UserFixture(World, Save);
                if (fixture == null) break;
                Team home = World.Team(fixture.HomeId);
                Team away = World.Team(fixture.AwayId);
                int seed = Career.SeedFor(Save, 700 + fixture.Round, fixture.HomeId, fixture.AwayId);
                Tactics homeTactics = home.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(home, seed);
                Tactics awayTactics = away.Id == Save.TeamId ? Save.Tactics : Career.AiTactics(away, seed + 17);
                MatchResultData result = Career.PlayQuick(World, ClubEngine.PrepareTeam(Save, home, fixture.Date),
                    ClubEngine.PrepareTeam(Save, away, fixture.Date),
                    homeTactics, awayTactics, seed,
                    ClubEngine.MatchLineup(Save, home, homeTactics, fixture.Date),
                    ClubEngine.MatchLineup(Save, away, awayTactics, fixture.Date), Save.FanSupport, Save.Morale);
                EuropeEngine.ApplyUserResult(World, Save, fixture, result);
                ClubEngine.AfterRound(World, Save, result, fixture);
                if (Save.Sacked) break;
            }
            if (!Save.Sacked && Career.SeasonFullyComplete(Save)) Save.Phase = "finished";
            Storage.Save(Save);
            ShowHome();
            if (!Save.Sacked)
                ShowToast(Career.SeasonFullyComplete(Save) ? "赛季全部结束，可以开启新赛季" : "仍有赛事未完成");
        }

        public void ShowToast(string message)
        {
            toast.Text = message;
            toast.Visible = true;
            toast.BringToFront();
            toastTimer.Stop();
            toastTimer.Start();
        }

        /* ------------------------------------------------------------------ */
        /* 外壳绘制                                                            */
        /* ------------------------------------------------------------------ */

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);

            GraphicsState state = g.Save();
            g.ScaleTransform((float)AppSettings.UiScale, (float)AppSettings.UiScale);
            DrawSidebar(g);
            DrawTopBar(g);
            g.Restore(state);
            cachedShellHits = new List<Hit>(shellHits);
            shellHits.Clear();
        }

        private void DrawSidebar(Graphics g)
        {
            using (SolidBrush brush = new SolidBrush(Theme.Sidebar))
                g.FillRectangle(brush, 0, 0, SidebarWidth, UiHeight);
            using (Pen pen = new Pen(Theme.LineSoft))
                g.DrawLine(pen, SidebarWidth - 1, 0, SidebarWidth - 1, UiHeight);

            // Logo
            Rectangle mark = new Rectangle(24, 25, 40, 40);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(new PointF[] {
                    new PointF(mark.Left, mark.Top + 6),
                    new PointF(mark.Left + 20, mark.Top),
                    new PointF(mark.Right, mark.Top + 6),
                    new PointF(mark.Right, mark.Top + 24),
                    new PointF(mark.Left + 20, mark.Bottom),
                    new PointF(mark.Left, mark.Top + 24)
                });
                using (SolidBrush brush = new SolidBrush(Theme.Gold))
                    g.FillPath(brush, path);
            }
            Theme.Center(g, "5L", Theme.FB(13f), Color.FromArgb(18, 24, 36), mark);
            Theme.Text(g, "FIVE LEAGUES", Theme.FB(9.8f), Theme.Ink, 74, 30);
            Theme.Text(g, "MANAGER 26/27", Theme.F(7.5f), Theme.Gold, 74, 48);

            Theme.Text(g, "教练工作台", Theme.F(8.2f), Theme.Dim, 26, 101);
            int y = 120;
            for (int i = 0; i < navKeys.Length; i++)
            {
                string key = navKeys[i];
                bool active = activeNav == key;
                bool hover = hoverNav == key;
                bool available = Save != null || key == "settings";
                Rectangle item = new Rectangle(14, y, SidebarWidth - 28, 32);
                if (active)
                {
                    Theme.FillRounded(g, item, 9, Color.FromArgb(24, 36, 58));
                    Theme.FillRounded(g, new Rectangle(14, y + 7, 3, 22), 2, Theme.Gold);
                }
                else if (hover && available)
                {
                    Theme.FillRounded(g, item, 9, Color.FromArgb(15, 24, 40));
                }
                Color iconColor = active ? Theme.Gold : (available ? Theme.Muted : Theme.Dim);
                Theme.Center(g, navIcons[i], Theme.Icon(11.5f), iconColor, new Rectangle(28, y, 26, 32));
                Theme.Text(g, navLabels[i], active ? Theme.FB(9.4f) : Theme.F(9.4f),
                    active ? Theme.Ink : (available ? Theme.Muted : Theme.Dim), 66, y + 7);

                string captured = key;
                AddSidebarHit(key, item, delegate { Navigate(captured); });
                y += 32;
            }

            int bottom = UiHeight - 210;
            if (Save != null)
            {
                Team team = World.Team(Save.TeamId);
                Rectangle card = new Rectangle(16, bottom, SidebarWidth - 32, 88);
                Theme.FillRounded(g, card, 10, Color.FromArgb(13, 21, 36));
                Theme.StrokeRounded(g, card, 10, Theme.LineSoft, 1);
                if (team != null)
                {
                    Theme.Shield(g, new Rectangle(28, bottom + 12, 42, 42), team.PrimaryColor, team.SecondaryColor, team.Short, false);
                    Theme.Text(g, TextUtil.Short(team.Short, 7), Theme.FB(9.4f), Theme.Ink, 80, bottom + 13);
                    Theme.Text(g, Career.RoundLabel(Save), Theme.F(7.8f), Theme.Muted, 80, bottom + 33);
                    Theme.Text(g, "预算 " + TextUtil.Money(Save.Budget), Theme.F(7.8f), Theme.Gold, 80, bottom + 51);
                }
                Theme.Text(g, "F5 快速保存", Theme.F(7.2f), Theme.Dim, 28, bottom + 64);
            }
            else
            {
                Theme.Text(g, "还没有进行中的生涯", Theme.F(8.2f), Theme.Dim, 26, bottom + 20);
            }

            Rectangle account = new Rectangle(16, UiHeight - 104, SidebarWidth - 32, 26);
            bool accountHover = hoverNav == "account";
            if (accountHover) Theme.FillRounded(g, account, 6, Theme.Panel2);
            Theme.Text(g, "账号 " + TextUtil.Short(AccountName, 8) + " · 切换", Theme.F(7.6f), accountHover ? Theme.Ink : Theme.Muted, 28, account.Y + 5);
            AddSidebarHit("account", account, delegate
            {
                if (!ConfirmLeaveLiveMatch("account")) return;
                SwitchAccountRequested = true;
                Close();
            });

            Rectangle newCareer = new Rectangle(16, UiHeight - 72, SidebarWidth - 32, 30);
            bool newHover = hoverNav == "new";
            if (newHover) Theme.FillRounded(g, newCareer, 8, Theme.Panel2);
            Theme.Text(g, Save != null ? "重新选择球队" : "选择球队", Theme.F(8.6f), newHover ? Theme.Ink : Theme.Muted, 30, newCareer.Y + 7);
            AddSidebarHit("new", newCareer, delegate { if (ConfirmLeaveLiveMatch("new")) ShowStart(); });

            Theme.Text(g, "v" + AppInfo.Version + " · 离线原生版", Theme.F(7.2f), Theme.Dim, 26, UiHeight - 26);
        }

        private void DrawTopBar(Graphics g)
        {
            using (SolidBrush brush = new SolidBrush(Theme.Bg))
                g.FillRectangle(brush, SidebarWidth, 0, UiWidth - SidebarWidth, TopHeight);
            using (Pen pen = new Pen(Theme.LineSoft))
                g.DrawLine(pen, SidebarWidth, TopHeight - 1, UiWidth, TopHeight - 1);

            Theme.Text(g, "工作台", Theme.F(8.0f), Theme.Dim, SidebarWidth + 30, 17);
            Theme.Text(g, "/", Theme.F(8.0f), Theme.Dim, SidebarWidth + 71, 17);
            Theme.Text(g, pageTitle, Theme.F(8.4f), Theme.Gold, SidebarWidth + 84, 17);
            if (Save != null)
            {
                Team team = World.Team(Save.TeamId);
                League league = World.LeagueById[Save.LeagueId];
                if (team != null)
                    Theme.Text(g, team.Name + " · " + league.Short + " · " + Save.Season + "/" + (Save.Season + 1) + " 赛季",
                        Theme.F(7.4f), Theme.Muted, SidebarWidth + 30, 37);
            }

            if (Save != null)
            {
                Rectangle season = new Rectangle(UiWidth - 360, 17, 150, 30);
                Theme.FillRounded(g, season, 15, Theme.Panel);
                Theme.StrokeRounded(g, season, 15, Theme.Line, 1);
                Theme.Center(g, Career.RoundLabel(Save), Theme.F(8.2f), Theme.Muted, season);

                Rectangle save = new Rectangle(UiWidth - 194, 15, 92, 34);
                Theme.Button(g, save, "存档", false, hoverNav == "save", true);
                AddTopHit("save", save, delegate { ShowSaveSlots(); });
            }

            Rectangle help = new Rectangle(UiWidth - 94, 15, 64, 34);
            Theme.GhostButton(g, help, "帮助", hoverNav == "help");
            AddTopHit("help", help, delegate { ShowHelp(); });
        }

        private readonly List<Hit> shellHits = new List<Hit>();

        private void AddSidebarHit(string key, Rectangle rect, Action action)
        {
            shellHits.Add(new Hit { Key = key, Rect = rect, Action = action, Fixed = true });
        }

        private void AddTopHit(string key, Rectangle rect, Action action)
        {
            shellHits.Add(new Hit { Key = key, Rect = rect, Action = action, Fixed = true });
        }

        private Point ToUiPoint(Point physical)
        {
            double scale = AppSettings.UiScale;
            return new Point((int)Math.Round(physical.X / scale), (int)Math.Round(physical.Y / scale));
        }

        private Hit FindShellHit(Point physical)
        {
            Point ui = ToUiPoint(physical);
            foreach (Hit hit in cachedShellHits)
            {
                if (hit.Rect.Contains(ui)) return hit;
            }
            return null;
        }

        /// <summary>给自测用：缩放后外壳（侧边栏/顶栏）的命中区域仍按逻辑坐标工作。</summary>
        public string ShellHitKeyAtForTest(int physicalX, int physicalY)
        {
            Hit hit = FindShellHit(new Point(physicalX, physicalY));
            return hit == null ? "" : hit.Key;
        }

        public Rectangle ShellHitBoundsForTest(string key)
        {
            foreach (Hit hit in cachedShellHits)
                if (hit.Key == key) return hit.Rect;
            return Rectangle.Empty;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hit target = FindShellHit(e.Location);
            string hover = target == null ? "" : target.Key;
            if (hover != hoverNav)
            {
                hoverNav = hover;
                Cursor = hover.Length > 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        private List<Hit> cachedShellHits = new List<Hit>();

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Hit target = FindShellHit(e.Location);
            if (target != null && target.Action != null) target.Action();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // shell paints everything; prevent flicker
        }


    }
}
