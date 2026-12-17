using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class SquadView : AppView
    {
        private string tab;
        private int pickingSlot = -1;
        private int pickerScroll;
        private string sliderKey = "";
        private readonly Dictionary<string, Rectangle> sliderRects = new Dictionary<string, Rectangle>();

        public override string Title { get { return "球队"; } }
        public override string NavKey { get { return "squad"; } }

        public SquadView(MainForm app, string initialTab) : base(app)
        {
            tab = string.IsNullOrEmpty(initialTab) ? "squad" : initialTab;
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 30;
            ContentHeight = Math.Max(H, 840);
            Team team = World.Team(App.Save.TeamId);
            League league = World.LeagueById[App.Save.LeagueId];

            Theme.Text(g, "SQUAD · " + league.Short + " · " + team.Stadium, Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "球队", Theme.FB(23f), Theme.Ink, pad, 42);
            Theme.Text(g, "阵容深度、首发选择与战术板。每个选择都有代价。", Theme.F(9.0f), Theme.Muted, pad, 96);

            DrawTabs(g, pad, 128);
            if (tab == "squad") RenderSquad(g, pad, 180, W - pad * 2, H, team);
            else if (tab == "lineup") RenderLineup(g, pad, 180, W - pad * 2, H, team);
            else if (tab == "training") RenderTraining(g, pad, 180, W - pad * 2, H, team);
            else RenderTactics(g, pad, 180, W - pad * 2, H, team);
        }

        private void DrawTabs(Graphics g, int x, int y)
        {
            string[] keys = { "squad", "lineup", "tactics", "training" };
            string[] labels = { "阵容名单", "首发与阵型", "战术板", "训练计划" };
            int cx = x;
            for (int i = 0; i < keys.Length; i++)
            {
                int width = i == 3 ? 112 : i == 2 ? 104 : 112;
                Rectangle pill = new Rectangle(cx, y, width, 38);
                bool active = tab == keys[i];
                Theme.FillRounded(g, pill, 9, active ? Theme.Panel3 : Theme.Panel);
                Theme.StrokeRounded(g, pill, 9, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, labels[i], active ? Theme.FB(9.2f) : Theme.F(9.2f), active ? Theme.Ink : Theme.Muted, pill);
                string captured = keys[i];
                AddHit("tab-" + keys[i], pill, delegate { tab = captured; pickingSlot = -1; sliderKey = ""; ResetScroll(); });
                cx += width + 8;
            }
        }

        private void RenderTraining(Graphics g, int x, int y, int width, int H, Team team)
        {
            Rectangle card = new Rectangle(x, y, width, 760);
            Theme.Card(g, card, 14);
            Theme.Text(g, "训练计划", Theme.FB(11f), Theme.Ink, x + 24, y + 20);
            Theme.Text(g, "一周训练同时影响体能、比赛状态和受伤风险。只放假能回满体能，但球员会生锈。",
                Theme.F(8.0f), Theme.Muted, x + 24, y + 46);
            int average = team.Players.Count == 0 ? 100 : (int)Math.Round(team.Players.Average(p => ClubEngine.FitnessFor(App.Save, p)));
            int sharp = team.Players.Count == 0 ? 60 : (int)Math.Round(team.Players.Average(p => ClubEngine.SharpnessFor(App.Save, p)));
            Theme.Text(g, "当前计划：" + ClubEngine.TrainingLabel(App.Save) + " · 全队平均体能 " + average +
                " · 平均状态 " + sharp,
                Theme.FB(9.0f), average < 65 || sharp < 60 ? Theme.Red : Theme.Gold, x + 24, y + 76);

            string[] keys = { "rest", "recovery", "balanced", "intense" };
            string[] titles = { "放假（不训练）", "恢复优先", "平衡训练", "高强度训练" };
            string[] fitnessLine = { "+20 体能", "+16 体能", "+10 体能", "+7 体能" };
            string[] sharpLine = { "状态 -9", "状态 -4", "状态 +2", "状态 +6" };
            string[] riskLine = { "无训练伤病", "无训练伤病", "训练伤病极低", "训练伤病偏高" };
            string[] detail = {
                "体能回满，但状态会一路生锈。",
                "适合连续双赛，代价是状态下滑。",
                "常规选择，体能和状态都稳。",
                "短期提状态，长期伤兵满营。"
            };
            int cardWidth = (width - 48 - 3 * 8) / 4;
            for (int i = 0; i < keys.Length; i++)
            {
                Rectangle option = new Rectangle(x + 24 + i * (cardWidth + 8), y + 108, cardWidth, 190);
                bool active = App.Save.TrainingPlan == keys[i];
                Theme.FillRounded(g, option, 10, active ? UiColor.Alpha(Theme.Gold, 28) : Theme.Panel2);
                Theme.StrokeRounded(g, option, 10, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Text(g, titles[i], Theme.FB(11f), active ? Theme.Gold : Theme.Ink, option.X + 16, option.Y + 16);
                Theme.Text(g, fitnessLine[i], Theme.FB(13f), Theme.Green, option.X + 16, option.Y + 44);
                Theme.Text(g, sharpLine[i], Theme.FB(9f), sharpLine[i].Contains("-") ? Theme.Red : Theme.Gold, option.X + 16, option.Y + 70);
                Theme.Text(g, riskLine[i], Theme.F(7.4f), i >= 2 ? Theme.Muted : Theme.Dim, option.X + 16, option.Y + 92);
                Theme.Text(g, detail[i], Theme.F(7.4f), Theme.Muted, option.X + 16, option.Y + 116);
                if (active) Theme.Text(g, "当前使用", Theme.F(7.2f), Theme.Gold, option.X + 16, option.Y + 164);
                string captured = keys[i];
                AddHit("training-" + captured, option, delegate { ApplyTraining(captured); });
            }

            Rectangle advice = new Rectangle(x + 24, y + 312, width - 48, 86);
            Theme.FillRounded(g, advice, 9, Theme.Panel2);
            Theme.Text(g, "教练建议", Theme.F(7.6f), Theme.Dim, advice.X + 16, advice.Y + 12);
            Theme.Text(g, "连续比赛时用「恢复优先」；有完整一周备战、状态还没满时用「高强度训练」冲几周；其余时间用「平衡训练」。",
                Theme.F(8.2f), Theme.Muted, advice.X + 16, advice.Y + 34);
            Theme.Text(g, "体能决定跑动和对抗（低于 60 开始明显掉），状态决定技术和决断；两者一起折算成战力系数。",
                Theme.F(8.2f), Theme.Muted, advice.X + 16, advice.Y + 56);

            // 主力体能/状态一览：解释为什么有些人该轮换。
            Theme.Text(g, "主力状态一览（按可用状态排序）", Theme.FB(9.6f), Theme.Ink, x + 24, y + 420);
            List<Player> ranked = team.Players
                .Where(p => ClubEngine.Available(App.Save, p))
                .OrderByDescending(p => ClubEngine.Readiness(App.Save, p))
                .ThenByDescending(p => p.Overall).Take(11).ToList();
            int rowY = y + 448;
            Theme.Text(g, "球员", Theme.F(7.4f), Theme.Dim, x + 28, rowY);
            Theme.Text(g, "体能", Theme.F(7.4f), Theme.Dim, x + 300, rowY);
            Theme.Text(g, "状态", Theme.F(7.4f), Theme.Dim, x + 370, rowY);
            Theme.Text(g, "可用度", Theme.F(7.4f), Theme.Dim, x + 440, rowY);
            Theme.Text(g, "说明", Theme.F(7.4f), Theme.Dim, x + 560, rowY);
            rowY += 22;
            foreach (Player player in ranked)
            {
                int fitness = ClubEngine.FitnessFor(App.Save, player);
                int sharpness = ClubEngine.SharpnessFor(App.Save, player);
                int readiness = ClubEngine.Readiness(App.Save, player);
                Theme.Position(g, new Rectangle(x + 28, rowY, 34, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 12), Theme.F(8.4f), Theme.Ink, x + 70, rowY + 1);
                Theme.Text(g, fitness.ToString(), Theme.FB(8.4f), fitness < 50 ? Theme.Red : fitness < 70 ? Theme.Gold : Theme.Green, x + 300, rowY + 1);
                Theme.Text(g, sharpness.ToString(), Theme.FB(8.4f), sharpness < 50 ? Theme.Red : sharpness < 70 ? Theme.Gold : Theme.Green, x + 370, rowY + 1);
                Theme.Text(g, readiness.ToString(), Theme.FB(8.4f), readiness < 55 ? Theme.Red : readiness < 72 ? Theme.Gold : Theme.Ink, x + 440, rowY + 1);
                string note = readiness >= 85 ? "状态良好" : readiness >= 70 ? "可用" : readiness >= 55 ? "该轮换" : "必须休息";
                Theme.Text(g, note, Theme.F(7.6f), readiness >= 70 ? Theme.Muted : Theme.Red, x + 560, rowY + 1);
                rowY += 24;
            }
            ContentHeight = Math.Max(ContentHeight, y + 790);
        }

        private void ApplyTraining(string plan)
        {
            string result = ClubEngine.SetTrainingPlan(App.Save, plan);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 阵容名单                                                            */
        /* ------------------------------------------------------------------ */

        private void RenderSquad(Graphics g, int x, int y, int width, int H, Team team)
        {
            List<Player> players = team.Players.OrderByDescending(p => p.Overall).ToList();
            int gap = 14;
            int statWidth = (width - gap * 3) / 4;
            string[] labels = { "阵容人数", "首发均分", "平均年龄", "位置覆盖" };
            string[] values = {
                players.Count.ToString(),
                team.AverageOverall.ToString("0.0"),
                players.Average(p => p.Age).ToString("0.0"),
                CoveredPositions(players) + " / 10"
            };
            string[] hints = { "26 人上限 · 轮换深度", "按最佳 11 人计算", "年轻球员成长更快", "门将到前锋" };
            for (int i = 0; i < 4; i++)
            {
                Rectangle card = new Rectangle(x + i * (statWidth + gap), y, statWidth, 92);
                Theme.Card(g, card, 12);
                Theme.Text(g, labels[i], Theme.F(7.8f), Theme.Muted, card.X + 16, card.Y + 14);
                Theme.Text(g, values[i], Theme.FB(16f), i == 1 ? Theme.Gold : Theme.Ink, card.X + 16, card.Y + 36);
                Theme.Text(g, hints[i], Theme.F(7.2f), Theme.Dim, card.X + 16, card.Y + 68);
            }

            int tableY = y + 110;
            int tableHeight = Math.Max(520, players.Count * 32 + 72);
            Rectangle cardTable = new Rectangle(x, tableY, width, tableHeight);
            Theme.Card(g, cardTable, 14);
            Theme.Text(g, "球员名单", Theme.FB(10.5f), Theme.Ink, x + 20, tableY + 18);
            Theme.Text(g, "综合评分由位置权重决定；绿色标记为首发", Theme.F(7.4f), Theme.Dim, x + 20, tableY + 44);

            int rowY = tableY + 68;
            int[] cols = SquadColumns(x, width);
            Theme.Text(g, "#", Theme.F(7.0f), Theme.Dim, x + 20, rowY);
            Theme.Text(g, "位置", Theme.F(7.0f), Theme.Dim, cols[1], rowY);
            Theme.Text(g, "姓名", Theme.F(7.0f), Theme.Dim, cols[2], rowY);
            Theme.Text(g, "年龄", Theme.F(7.0f), Theme.Dim, cols[3], rowY);
            Theme.Text(g, "综合", Theme.F(7.0f), Theme.Dim, cols[4], rowY);
            Theme.Text(g, "速度", Theme.F(7.0f), Theme.Dim, cols[5], rowY);
            Theme.Text(g, "射门", Theme.F(7.0f), Theme.Dim, cols[6], rowY);
            Theme.Text(g, "传球", Theme.F(7.0f), Theme.Dim, cols[7], rowY);
            Theme.Text(g, "防守", Theme.F(7.0f), Theme.Dim, cols[8], rowY);
            Theme.Text(g, "体能", Theme.F(7.0f), Theme.Dim, cols[9], rowY);
            Theme.Divider(g, x + 18, rowY + 20, x + width - 18);
            rowY += 28;

            List<string> starters = CurrentLineup();
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                bool starter = starters.Contains(player.Id);
                if (starter)
                    Theme.FillRounded(g, new Rectangle(x + 12, rowY - 4, width - 24, 29), 6, Color.FromArgb(27, 41, 64));
                Theme.Text(g, (i + 1).ToString(), Theme.F(8.0f), starter ? Theme.Gold : Theme.Dim, x + 20, rowY + 1);
                Theme.Position(g, new Rectangle(cols[1], rowY, 36, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 12), starter ? Theme.FB(9.0f) : Theme.F(9.0f),
                    starter ? Theme.Ink : Theme.Muted, cols[2], rowY + 1);
                Theme.Center(g, player.Age.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[3] - 8, rowY, 34, 22));
                Theme.Center(g, player.Overall.ToString(), Theme.FB(9.2f), player.Overall >= 85 ? Theme.Gold : Theme.Ink, new Rectangle(cols[4] - 8, rowY, 34, 22));
                Theme.Center(g, player.Attributes.Pace.ToString(), Theme.F(8.0f), Theme.Muted, new Rectangle(cols[5] - 8, rowY, 34, 22));
                Theme.Center(g, player.Attributes.Finishing.ToString(), Theme.F(8.0f), Theme.Muted, new Rectangle(cols[6] - 8, rowY, 34, 22));
                Theme.Center(g, player.Attributes.Passing.ToString(), Theme.F(8.0f), Theme.Muted, new Rectangle(cols[7] - 8, rowY, 34, 22));
                Theme.Center(g, player.Attributes.Defending.ToString(), Theme.F(8.0f), Theme.Muted, new Rectangle(cols[8] - 8, rowY, 34, 22));
                int fitness = ClubEngine.FitnessFor(App.Save, player);
                Theme.Center(g, fitness.ToString(), Theme.FB(8.0f), fitness < 50 ? Theme.Red : fitness < 70 ? Theme.Gold : Theme.Green,
                    new Rectangle(cols[9] - 8, rowY, 34, 22));
                if (!ClubEngine.Available(App.Save, player))
                    Theme.Badge(g, new Rectangle(x + width - 124, rowY + 2, 54, 18), ClubEngine.StatusLabel(App.Save, player), Theme.Red, true);
                else if (InternationalEngine.OnDuty(App.Save, player.Id))
                    Theme.Badge(g, new Rectangle(x + width - 124, rowY + 2, 54, 18), "国脚", Theme.Gold, true);
                else if (App.Save.TransferRequests.Contains(player.Id))
                    Theme.Badge(g, new Rectangle(x + width - 124, rowY + 2, 54, 18), "申请离队", Theme.Red, true);
                else if (App.Save.Unhappy.Contains(player.Id))
                    Theme.Badge(g, new Rectangle(x + width - 124, rowY + 2, 54, 18), "不满", Theme.Red, true);
                else if (starter)
                    Theme.Badge(g, new Rectangle(x + width - 66, rowY + 2, 46, 18), "首发", Theme.Green, true);
                rowY += 32;
            }
            ContentHeight = Math.Max(ContentHeight, tableY + tableHeight + 24);
        }

        private int[] SquadColumns(int x, int width)
        {
            int[] cols = new int[10];
            cols[1] = x + 56;
            cols[2] = x + 96;
            cols[3] = x + width - 430;
            cols[4] = x + width - 384;
            cols[5] = x + width - 332;
            cols[6] = x + width - 286;
            cols[7] = x + width - 240;
            cols[8] = x + width - 194;
            cols[9] = x + width - 148;
            return cols;
        }

        private int CoveredPositions(List<Player> players)
        {
            HashSet<string> set = new HashSet<string>(players.Select(p => p.Position));
            return set.Count;
        }

        /* ------------------------------------------------------------------ */
        /* 首发与阵型                                                          */
        /* ------------------------------------------------------------------ */

        private void RenderLineup(Graphics g, int x, int y, int width, int H, Team team)
        {
            int pitchWidth = (int)(width * 0.56);
            int pitchHeight = 620;
            RenderPitch(g, x, y, pitchWidth, pitchHeight, team);
            RenderLineupList(g, x + pitchWidth + 16, y, width - pitchWidth - 16, pitchHeight, team);
            ContentHeight = Math.Max(ContentHeight, y + pitchHeight + 24);
        }

        private void RenderPitch(Graphics g, int x, int y, int width, int height, Team team)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 15);
            Theme.Text(g, "首发 XI · " + App.Save.Tactics.Formation, Theme.FB(10.5f), Theme.Ink, x + 18, y + 18);
            Theme.Right(g, "点击球员更换", Theme.F(7.6f), Theme.Dim, new Rectangle(x + width - 150, y + 18, 132, 20));

            Rectangle available = new Rectangle(x + 16, y + 46, width - 32, height - 62);
            Rectangle field = PitchRenderer.Fit(available);
            PitchRenderer.DrawField(g, field, team.PrimaryColor, Theme.Panel3);

            List<Player> xi = CurrentLineupPlayers(team);
            if (xi.Count == 0) return;
            PointF[] coords = Formations.Coordinates(App.Save.Tactics.Formation);

            for (int i = 0; i < xi.Count && i < coords.Length; i++)
            {
                Player player = xi[i];
                PointF point = PitchRenderer.FormationPoint(field, coords[i], true);
                float px = point.X;
                float py = point.Y;
                int radius = 17;
                Rectangle dot = new Rectangle((int)px - radius, (int)py - radius, radius * 2, radius * 2);
                bool hover = Hover("slot-" + i);
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
                    g.FillEllipse(shadow, dot.X + 2, dot.Y + 3, dot.Width, dot.Height);
                using (SolidBrush fill = new SolidBrush(hover ? Theme.Hover(team.PrimaryColor, 0.18) : team.PrimaryColor))
                    g.FillEllipse(fill, dot);
                using (Pen outline = new Pen(Color.FromArgb(225, 255, 255, 255), 1.4f))
                    g.DrawEllipse(outline, dot);
                Theme.Center(g, player.Position, Theme.FB(6.8f), ContrastColor(team.PrimaryColor), dot);

                string label = TextUtil.Short(player.Name, 7);
                Rectangle labelRect = new Rectangle((int)px - 48, (int)py + 19, 96, 16);
                using (SolidBrush back = new SolidBrush(Color.FromArgb(160, 7, 12, 22)))
                    g.FillRectangle(back, labelRect);
                Theme.Center(g, label, Theme.F(6.8f), Theme.Ink, labelRect);
                int stamina = ClubEngine.FitnessFor(App.Save, player);
                Rectangle staminaBadge = new Rectangle((int)px - 18, (int)py + 34, 36, 14);
                Theme.FillRounded(g, staminaBadge, 5, Theme.Panel3);
                Theme.Center(g, stamina.ToString(), Theme.FB(6.8f), stamina < 55 ? Theme.Red : stamina < 75 ? Theme.Gold : Theme.Green, staminaBadge);

                int captured = i;
                AddHit("slot-" + i, new Rectangle(dot.X - 8, dot.Y - 8, dot.Width + 16, dot.Height + 34),
                    delegate { pickingSlot = captured; pickerScroll = 0; });
            }
        }

        private void RenderLineupList(Graphics g, int x, int y, int width, int height, Team team)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 15);
            Theme.Text(g, "首发名单", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, App.Save.Tactics.Formation + " · " + Formations.Description(App.Save.Tactics.Formation),
                Theme.F(7.2f), Theme.Muted, x + 20, y + 44);

            List<Player> xi = CurrentLineupPlayers(team);
            string[] slots = Formations.Slots(App.Save.Tactics.Formation);
            int rowY = y + 68;
            for (int i = 0; i < slots.Length; i++)
            {
                Player player = i < xi.Count ? xi[i] : null;
                Rectangle row = new Rectangle(x + 12, rowY, width - 24, 30);
                if (Hover("lineup-" + i)) Theme.FillRounded(g, row, 7, Theme.Panel2);
                Theme.Text(g, slots[i], Theme.FB(8.0f), Theme.PositionColor(slots[i]), x + 20, rowY + 9);
                if (player == null)
                {
                    Theme.Text(g, "未选择", Theme.F(8.2f), Theme.Dim, x + 58, rowY + 9);
                }
                else
                {
                    int fit = (int)Math.Round(Positions.Fit(slots[i], player.Position) * 100);
                    Theme.Text(g, TextUtil.Short(player.Name, 10), Theme.F(8.8f), ClubEngine.Available(App.Save, player) ? Theme.Ink : Theme.Red, x + 58, rowY + 5);
                    int fitness = ClubEngine.FitnessFor(App.Save, player);
                    int sharpness = ClubEngine.SharpnessFor(App.Save, player);
                    Theme.Text(g, "体能 " + fitness + " · 状态 " + sharpness + " · " + Engine.RoleFor(player) +
                        (ClubEngine.Available(App.Save, player) ? "" : " · " + ClubEngine.StatusLabel(App.Save, player)),
                        Theme.F(6.5f), fitness < 50 ? Theme.Red : sharpness < 50 ? Theme.Gold : Theme.Dim, x + 58, rowY + 19);
                    Theme.Right(g, player.Overall + " · " + fit + "%", Theme.FB(8.4f),
                        fit >= 100 ? Theme.Green : fit >= 70 ? Theme.Muted : Theme.Red,
                        new Rectangle(x + width - 118, rowY, 102, 30));
                }
                int captured = i;
                AddHit("lineup-" + i, row, delegate { pickingSlot = captured; pickerScroll = 0; });
                rowY += 32;
            }

            int ratingY = y + height - 186;
            Theme.Divider(g, x + 20, ratingY - 10, x + width - 20);
            TeamRating rating = Engine.RateXI(xi, App.Save.Tactics);
            Theme.Text(g, "球队评分", Theme.FB(8.8f), Theme.Ink, x + 20, ratingY);
            DrawRating(g, x + 20, ratingY + 24, width - 40, "进攻", rating.Attack, Theme.Red);
            DrawRating(g, x + 20, ratingY + 52, width - 40, "防守", rating.Defense, Theme.Blue);
            DrawRating(g, x + 20, ratingY + 80, width - 40, "控制", rating.Control, Theme.Green);

            Rectangle auto = new Rectangle(x + 20, y + height - 58, width - 40, 40);
            Theme.Button(g, auto, "自动选择最佳 11 人", false, Hover("auto"), true);
            AddHit("auto", auto, AutoPickLineup);
        }

        private void DrawRating(Graphics g, int x, int y, int width, string label, double value, Color color)
        {
            Theme.Text(g, label, Theme.F(7.8f), Theme.Muted, x, y + 1);
            Theme.Bar(g, new Rectangle(x + 44, y + 5, width - 92, 6), value, 100, color);
            Theme.Right(g, value.ToString("0.0"), Theme.FB(8.0f), Theme.Ink, new Rectangle(x + width - 40, y - 2, 36, 18));
        }

        private void AutoPickLineup()
        {
            Team team = World.Team(App.Save.TeamId);
            List<Player> best = Engine.PickBestXI(team, App.Save.Tactics);
            App.Save.Lineup = best.Select(p => p.Id).ToList();
            App.AutoSave();
            App.ShowToast("已按位置适配选择最佳阵容");
        }

        /* ------------------------------------------------------------------ */
        /* 战术板                                                              */
        /* ------------------------------------------------------------------ */

        private void RenderTactics(Graphics g, int x, int y, int width, int H, Team team)
        {
            Theme.Text(g, "一键风格", Theme.FB(10.0f), Theme.Ink, x, y);
            Theme.Text(g, "预设只是起点，下面的滑条才是细节。", Theme.F(7.6f), Theme.Dim, x + 78, y + 2);
            int gap = 12;
            int cardWidth = (width - gap * 3) / 4;
            string[] names = { "高位逼抢", "稳守反击", "控球渗透", "两翼齐飞" };
            string[] descs = { "抢回球权，身后真空", "低位防守，快速直接", "短传推进，耐心寻空", "拉开宽度，多传中" };
            for (int i = 0; i < 4; i++)
            {
                Rectangle card = new Rectangle(x + i * (cardWidth + gap), y + 24, cardWidth, 82);
                bool hover = Hover("preset-" + i);
                Theme.FillRounded(g, card, 10, hover ? Theme.Panel3 : Theme.Panel);
                Theme.StrokeRounded(g, card, 10, Theme.LineSoft, 1);
                Theme.Text(g, names[i], Theme.FB(9.4f), Theme.Ink, card.X + 14, card.Y + 14);
                Theme.Text(g, descs[i], Theme.F(7.2f), Theme.Muted, card.X + 14, card.Y + 36);
                Theme.Text(g, PresetShape(i), Theme.F(7.0f), Theme.Gold, card.X + 14, card.Y + 56);
                int captured = i;
                AddHit("preset-" + i, card, delegate { ApplyPreset(captured); });
            }

            int y2 = y + 126;
            int leftWidth = (int)(width * 0.42);
            RenderFormations(g, x, y2, leftWidth, 310);
            RenderSliders(g, x + leftWidth + 16, y2, width - leftWidth - 16, 310);
            RenderSetPieces(g, x, y2 + 326, leftWidth, 160);
            RenderTacticalSummary(g, x + leftWidth + 16, y2 + 326, width - leftWidth - 16, 160);
            ContentHeight = Math.Max(ContentHeight, y2 + 510);
        }

        private string PresetShape(int index)
        {
            string[] shapes = { "4-3-3 · 压迫 82", "4-4-2 · 防线 35", "4-2-3-1 · 节奏 38", "4-3-3 · 宽度 82" };
            return shapes[index];
        }

        private void RenderFormations(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 13);
            Theme.Text(g, "阵型", Theme.FB(10.0f), Theme.Ink, x + 18, y + 16);
            Theme.Text(g, Formations.Description(App.Save.Tactics.Formation), Theme.F(7.2f), Theme.Muted, x + 18, y + 36);

            int cell = (width - 36 - 10) / 2;
            for (int i = 0; i < Formations.Ids.Length; i++)
            {
                string id = Formations.Ids[i];
                Rectangle option = new Rectangle(x + 18 + (i % 2) * (cell + 10), y + 66 + (i / 2) * 106, cell, 94);
                bool active = App.Save.Tactics.Formation == id;
                Theme.FillRounded(g, option, 8, active ? Color.FromArgb(38, 55, 84) : Theme.Panel2);
                Theme.StrokeRounded(g, option, 8, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Text(g, id, Theme.FB(10.2f), active ? Theme.Gold : Theme.Ink, option.X + 12, option.Y + 10);
                DrawMiniFormation(g, new Rectangle(option.X + 12, option.Y + 30, option.Width - 24, 50), id, active ? Theme.Gold : Theme.Muted);
                string captured = id;
                AddHit("formation-" + id, option, delegate { SetFormation(captured); });
            }
        }

        private void DrawMiniFormation(Graphics g, Rectangle rect, string formation, Color color)
        {
            PointF[] coords = Formations.Coordinates(formation);
            for (int i = 0; i < coords.Length; i++)
            {
                float px = rect.X + coords[i].X * rect.Width;
                float py = rect.Y + coords[i].Y * rect.Height;
                using (SolidBrush brush = new SolidBrush(i == 0 ? Theme.Gold : color))
                    g.FillEllipse(brush, px - 2.2f, py - 2.2f, 4.4f, 4.4f);
            }
        }

        private void RenderSliders(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 13);
            Theme.Text(g, "比赛指令", Theme.FB(10.0f), Theme.Ink, x + 18, y + 16);
            Theme.Text(g, "拖动滑条，攻防两端会同时变化", Theme.F(7.2f), Theme.Muted, x + 18, y + 36);
            sliderRects.Clear();

            string[] keys = { "pressing", "lineHeight", "tempo", "width" };
            string[] labels = { "压迫强度", "防线高度", "比赛节奏", "进攻宽度" };
            string[] lows = { "收缩", "深度防守", "控制", "中路" };
            string[] highs = { "狂奔逼抢", "压上进攻", "快打", "拉开边路" };
            int[] values = {
                App.Save.Tactics.Pressing, App.Save.Tactics.LineHeight,
                App.Save.Tactics.Tempo, App.Save.Tactics.Width
            };
            for (int i = 0; i < 4; i++)
            {
                int rowY = y + 70 + i * 58;
                Theme.Text(g, labels[i], Theme.FB(8.6f), Theme.Ink, x + 18, rowY);
                Theme.Right(g, values[i].ToString(), Theme.FB(8.8f), Theme.Gold, new Rectangle(x + width - 58, rowY - 2, 38, 20));
                Rectangle track = new Rectangle(x + 18, rowY + 25, width - 36, 8);
                Theme.FillRounded(g, track, 4, Color.FromArgb(32, 47, 71));
                int filled = (int)(track.Width * values[i] / 100.0);
                Theme.FillRounded(g, new Rectangle(track.X, track.Y, Math.Max(4, filled), track.Height), 4, Theme.Gold);
                int knobX = track.X + filled;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                    g.FillEllipse(shadow, knobX - 8, track.Y - 5, 18, 18);
                using (SolidBrush knob = new SolidBrush(Color.FromArgb(255, 245, 225)))
                    g.FillEllipse(knob, knobX - 7, track.Y - 4, 16, 16);
                using (Pen pen = new Pen(Theme.GoldDeep, 1))
                    g.DrawEllipse(pen, knobX - 7, track.Y - 4, 16, 16);
                Theme.Text(g, lows[i], Theme.F(6.8f), Theme.Dim, x + 18, rowY + 37);
                Theme.Right(g, highs[i], Theme.F(6.8f), Theme.Dim, new Rectangle(x + width - 120, rowY + 37, 102, 18));

                Rectangle hitRect = new Rectangle(track.X - 6, rowY + 14, track.Width + 12, 30);
                sliderRects[keys[i]] = hitRect;
                AddHit("slider-" + keys[i], hitRect, delegate { });
            }
        }

        private void RenderSetPieces(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 13);
            Theme.Text(g, "传球与定位球", Theme.FB(10.0f), Theme.Ink, x + 18, y + 16);
            Theme.Text(g, "传球风格", Theme.F(7.8f), Theme.Muted, x + 18, y + 44);
            string[] passKeys = { "short", "mixed", "long" };
            string[] passLabels = { "短传", "混合", "长传" };
            int px = x + 88;
            for (int i = 0; i < 3; i++)
            {
                Rectangle pill = new Rectangle(px, y + 38, 58, 26);
                bool active = App.Save.Tactics.Passing == passKeys[i];
                DrawChoice(g, pill, passLabels[i], active, "pass-" + passKeys[i]);
                string captured = passKeys[i];
                AddHit("pass-" + passKeys[i], pill, delegate { App.Save.Tactics.Passing = captured; App.AutoSave(); });
                px += 62;
            }

            Theme.Text(g, "定位球", Theme.F(7.8f), Theme.Muted, x + 18, y + 90);
            string[] setKeys = { "near", "far", "short" };
            string[] setLabels = { "前点", "后点", "短传" };
            int sx = x + 88;
            for (int i = 0; i < 3; i++)
            {
                Rectangle pill = new Rectangle(sx, y + 84, 58, 26);
                bool active = App.Save.Tactics.SetPiece == setKeys[i];
                DrawChoice(g, pill, setLabels[i], active, "set-" + setKeys[i]);
                string captured = setKeys[i];
                AddHit("set-" + setKeys[i], pill, delegate { App.Save.Tactics.SetPiece = captured; App.AutoSave(); });
                sx += 62;
            }

            Theme.Text(g, "定位球会改变出现频率和射门质量。", Theme.F(6.8f), Theme.Dim, x + 18, y + 124);
        }

        private void DrawChoice(Graphics g, Rectangle rect, string label, bool active, string key)
        {
            Theme.FillRounded(g, rect, 7, active ? UiColor.Alpha(Theme.Gold, 32) : Theme.Panel2);
            Theme.StrokeRounded(g, rect, 7, active ? Theme.Gold : Theme.LineSoft, 1);
            Theme.Center(g, label, active ? Theme.FB(7.8f) : Theme.F(7.8f), active ? Theme.Gold : Theme.Muted, rect);
        }

        private void RenderTacticalSummary(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 13);
            Theme.Text(g, "这套战术的代价", Theme.FB(10.0f), Theme.Ink, x + 18, y + 16);
            TacticalMods mods = Engine.Mods(App.Save.Tactics);
            int rowY = y + 48;
            DrawMod(g, x + 18, rowY, width - 36, "进攻", mods.Attack, Theme.Red);
            DrawMod(g, x + 18, rowY + 26, width - 36, "防守", mods.Defense, Theme.Blue);
            DrawMod(g, x + 18, rowY + 52, width - 36, "控制", mods.Control, Theme.Green);
            DrawMod(g, x + 18, rowY + 78, width - 36, "机会", mods.Chance, Theme.Gold);
            Theme.Text(g, "滑条越极端，收益和风险越明显。", Theme.F(6.8f), Theme.Dim, x + 18, y + height - 20);
        }

        private void DrawMod(Graphics g, int x, int y, int width, string label, double value, Color color)
        {
            double percent = (value - 1) * 100;
            Theme.Text(g, label, Theme.F(7.8f), Theme.Muted, x, y + 1);
            Theme.Text(g, (percent >= 0 ? "+" : "") + percent.ToString("0.0") + "%", Theme.FB(8.0f),
                percent >= 0 ? color : Theme.Red, x + 44, y);
            Rectangle bar = new Rectangle(x + 112, y + 5, width - 112, 6);
            Theme.FillRounded(g, bar, 3, Color.FromArgb(30, 45, 68));
            int center = bar.X + bar.Width / 2;
            int amount = (int)(bar.Width / 2 * Math.Min(1, Math.Abs(percent) / 25.0));
            if (amount > 0)
            {
                if (percent >= 0) Theme.FillRounded(g, new Rectangle(center, bar.Y, amount, bar.Height), 3, color);
                else Theme.FillRounded(g, new Rectangle(center - amount, bar.Y, amount, bar.Height), 3, Theme.Red);
            }
        }

        private void ApplyPreset(int index)
        {
            Tactics t = App.Save.Tactics;
            if (index == 0)
            {
                t.Formation = "4-3-3"; t.Pressing = 82; t.LineHeight = 70; t.Tempo = 72; t.Width = 60; t.Passing = "short"; t.SetPiece = "near";
            }
            else if (index == 1)
            {
                t.Formation = "4-4-2"; t.Pressing = 42; t.LineHeight = 35; t.Tempo = 62; t.Width = 55; t.Passing = "long"; t.SetPiece = "far";
            }
            else if (index == 2)
            {
                t.Formation = "4-2-3-1"; t.Pressing = 55; t.LineHeight = 50; t.Tempo = 38; t.Width = 45; t.Passing = "short"; t.SetPiece = "short";
            }
            else
            {
                t.Formation = "4-3-3"; t.Pressing = 60; t.LineHeight = 55; t.Tempo = 58; t.Width = 82; t.Passing = "mixed"; t.SetPiece = "near";
            }
            App.AutoSave();
            App.ShowToast("已套用战术预设");
        }

        private void SetFormation(string formation)
        {
            App.Save.Tactics.Formation = formation;
            App.AutoSave();
        }

        /* ------------------------------------------------------------------ */
        /* 球员选择器                                                          */
        /* ------------------------------------------------------------------ */

        public void OpenPickerForTest(int slot)
        {
            pickingSlot = slot;
            pickerScroll = 0;
            Invalidate();
        }

        public void ClosePickerForTest()
        {
            pickingSlot = -1;
            Invalidate();
        }

        /// <summary>测试用：连续给两个位置换人，确认面板不会关。</summary>
        public string AssignTwoForTest()
        {
            Team team = World.Team(App.Save.TeamId);
            int changed = 0;
            for (int slot = 0; slot < 2; slot++)
            {
                pickingSlot = slot;
                List<string> lineup = CurrentLineup();
                string[] slots = Formations.Slots(App.Save.Tactics.Formation);
                string slotCode = slots[Math.Min(slot, slots.Length - 1)];
                Player candidate = team.Players
                    .Where(p => !lineup.Contains(p.Id))
                    .OrderByDescending(p => p.Overall * Positions.Fit(slotCode, p.Position))
                    .FirstOrDefault();
                if (candidate == null) break;
                string before = lineup.Count > slot ? lineup[slot] : "";
                AssignPlayer(candidate.Id);
                List<string> after = CurrentLineup();
                if (after.Count > slot && after[slot] == candidate.Id && after[slot] != before) changed++;
            }
            return "changed=" + changed + " panelOpen=" + (pickingSlot >= 0) + " slot=" + pickingSlot;
        }

        protected override void RenderFixed(Graphics g)
        {
            OverlayActive = pickingSlot >= 0;
            if (pickingSlot < 0) return;
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int panelWidth = Math.Min(900, Width - 40);
            int panelHeight = Math.Min(740, Height - 40);
            int x = (Width - panelWidth) / 2;
            int y = (Height - panelHeight) / 2;
            Rectangle panel = new Rectangle(x, y, panelWidth, panelHeight);
            Theme.FillRounded(g, panel, 14, Theme.Panel);
            Theme.StrokeRounded(g, panel, 14, Color.FromArgb(80, 108, 150), 1);

            string slot = Formations.Slots(App.Save.Tactics.Formation)[Math.Min(pickingSlot, 10)];
            Team team = World.Team(App.Save.TeamId);
            Theme.Text(g, "调整首发", Theme.FB(15f), Theme.Ink, x + 24, y + 18);
            Theme.Text(g, "点左侧位置、再点右侧球员，可以连续改多人。", Theme.F(8.0f), Theme.Muted, x + 24, y + 46);
            Theme.Text(g, "当前：" + slot + " · " + Positions.Label(slot) + " · 综合 × 位置适配排序，已在首发的会自动互换",
                Theme.F(7.8f), Theme.Gold, x + 24, y + 66);

            Rectangle close = new Rectangle(x + panelWidth - 84, y + 20, 60, 30);
            Theme.GhostButton(g, close, "完成", Hover("picker-close"));
            AddHit("picker-close", close, delegate { pickingSlot = -1; }, true);

            // 左列：11 个首发位置，点一下就切换当前要改的位置，不用关面板。
            List<Player> current = CurrentLineupPlayers(team);
            int slotWidth = 236;
            int slotTop = y + 100;
            for (int i = 0; i < 11; i++)
            {
                string slotCode = Formations.Slots(App.Save.Tactics.Formation)[Math.Min(i, 10)];
                Player held = i < current.Count ? current[i] : null;
                bool active = i == pickingSlot;
                Rectangle row = new Rectangle(x + 18, slotTop + i * 34, slotWidth, 31);
                if (active) Theme.FillRounded(g, row, 6, UiColor.Alpha(Theme.Gold, 26));
                else if (Hover("slot-" + i)) Theme.FillRounded(g, row, 6, Theme.Panel2);
                Theme.Position(g, new Rectangle(row.X + 8, row.Y + 6, 32, 18), slotCode);
                Theme.Text(g, held != null ? TextUtil.Short(held.Name, 9) : "空缺", Theme.F(8.2f),
                    active ? Theme.Gold : held != null ? Theme.Ink : Theme.Red, row.X + 48, row.Y + 6);
                int capturedSlot = i;
                AddHit("slot-" + i, row, delegate { pickingSlot = capturedSlot; pickerScroll = 0; }, true);
            }

            int listX = x + 18 + slotWidth + 14;
            int listWidth = panelWidth - (listX - x) - 18;
            List<Player> players = team.Players
                .OrderByDescending(p => p.Overall * Positions.Fit(slot, p.Position))
                .ThenByDescending(p => p.Overall).ToList();
            List<string> starters = CurrentLineup();
            int rowHeight = 31;
            int listTop = y + 100;
            int visible = Math.Max(1, (panelHeight - 120) / rowHeight);
            int maxScroll = Math.Max(0, players.Count - visible);
            pickerScroll = Math.Max(0, Math.Min(maxScroll, pickerScroll));

            for (int i = 0; i < visible && i + pickerScroll < players.Count; i++)
            {
                Player player = players[i + pickerScroll];
                int index = i + pickerScroll;
                Rectangle row = new Rectangle(listX, listTop + i * rowHeight, listWidth, rowHeight - 2);
                bool starter = starters.Contains(player.Id);
                bool hover = Hover("pick-" + player.Id);
                if (hover) Theme.FillRounded(g, row, 6, Theme.Panel3);
                else if (index % 2 == 0) Theme.FillRounded(g, row, 6, Color.FromArgb(15, 24, 40));
                if (starter) Theme.FillRounded(g, new Rectangle(row.X, row.Y + 5, 3, 18), 2, Theme.Green);
                Theme.Position(g, new Rectangle(row.X + 10, row.Y + 6, 32, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 12), Theme.F(8.6f), starter ? Theme.Ink : Theme.Muted, row.X + 50, row.Y + 6);
                int fit = (int)Math.Round(Positions.Fit(slot, player.Position) * 100);
                Theme.Text(g, player.Age + " 岁 · 体能 " + ClubEngine.FitnessFor(App.Save, player) +
                    (ClubEngine.Available(App.Save, player) ? "" : " · " + ClubEngine.StatusLabel(App.Save, player)),
                    Theme.F(7.0f), ClubEngine.Available(App.Save, player) ? Theme.Dim : Theme.Red, row.X + 186, row.Y + 7);
                Theme.Right(g, "有效 " + (int)Math.Round(player.Overall * Positions.Fit(slot, player.Position)),
                    Theme.FB(8.2f), fit >= 100 ? Theme.Green : fit >= 70 ? Theme.Gold : Theme.Red,
                    new Rectangle(row.Right - 84, row.Y, 76, row.Height));
                Theme.Right(g, player.Overall + " · " + fit + "%", Theme.FB(8.2f),
                    fit >= 100 ? Theme.Green : Theme.Muted, new Rectangle(row.Right - 172, row.Y, 84, row.Height));
                if (starter)
                    Theme.Badge(g, new Rectangle(row.Right - 232, row.Y + 6, 44, 18), "首发", Theme.Green, true);

                string captured = player.Id;
                AddHit("pick-" + player.Id, row, delegate { AssignPlayer(captured); }, true);
            }

            if (players.Count > visible)
            {
                Theme.Text(g, "滚轮查看更多 · " + (pickerScroll + 1) + "-" + Math.Min(players.Count, pickerScroll + visible) + " / " + players.Count,
                    Theme.F(7.0f), Theme.Dim, listX, y + panelHeight - 24);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (pickingSlot < 0 && tab == "tactics")
            {
                // 控件坐标是物理像素；滑条矩形是逻辑内容坐标，必须同时处理 UiScale 和滚动。
                Point logical = new Point(
                    (int)Math.Round(e.X / AppSettings.UiScale),
                    (int)Math.Round(e.Y / AppSettings.UiScale) + ScrollY);
                foreach (KeyValuePair<string, Rectangle> pair in sliderRects)
                {
                    if (pair.Value.Contains(logical))
                    {
                        sliderKey = pair.Key;
                        UpdateSlider(pair.Key, logical.X);
                        return;
                    }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!string.IsNullOrEmpty(sliderKey))
            {
                int logicalX = (int)Math.Round(e.X / AppSettings.UiScale);
                UpdateSlider(sliderKey, logicalX);
                return;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!string.IsNullOrEmpty(sliderKey))
            {
                sliderKey = "";
                App.AutoSave();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (pickingSlot >= 0)
            {
                pickerScroll = Math.Max(0, pickerScroll - Math.Sign(e.Delta));
                Invalidate();
                return;
            }
            base.OnMouseWheel(e);
        }

        private void UpdateSlider(string key, int mouseX)
        {
            int value;
            if (key == "pressing") value = ValueFromMouse(sliderRects[key], mouseX, App.Save.Tactics.Pressing);
            else if (key == "lineHeight") value = ValueFromMouse(sliderRects[key], mouseX, App.Save.Tactics.LineHeight);
            else if (key == "tempo") value = ValueFromMouse(sliderRects[key], mouseX, App.Save.Tactics.Tempo);
            else value = ValueFromMouse(sliderRects[key], mouseX, App.Save.Tactics.Width);

            if (key == "pressing") App.Save.Tactics.Pressing = value;
            else if (key == "lineHeight") App.Save.Tactics.LineHeight = value;
            else if (key == "tempo") App.Save.Tactics.Tempo = value;
            else App.Save.Tactics.Width = value;
            Invalidate();
        }

        private int ValueFromMouse(Rectangle hitRect, int mouseX, int fallback)
        {
            int trackX = hitRect.X + 6;
            int trackWidth = hitRect.Width - 12;
            if (trackWidth <= 0) return fallback;
            double ratio = (mouseX - trackX) / (double)trackWidth;
            return Math.Max(0, Math.Min(100, (int)Math.Round(ratio * 100)));
        }

        private void AssignPlayer(string playerId)
        {
            Team team = World.Team(App.Save.TeamId);
            string[] slots = Formations.Slots(App.Save.Tactics.Formation);
            List<Player> current = CurrentLineupPlayers(team);
            List<string> ids = current.Select(p => p.Id).ToList();
            while (ids.Count < slots.Length)
                ids.Add("");
            if (pickingSlot < 0 || pickingSlot >= ids.Count) { pickingSlot = -1; return; }

            int existing = ids.IndexOf(playerId);
            if (existing >= 0 && existing != pickingSlot)
            {
                string old = ids[pickingSlot];
                ids[pickingSlot] = playerId;
                ids[existing] = old;
            }
            else
            {
                ids[pickingSlot] = playerId;
            }
            App.Save.Lineup = ids.Where(id => !string.IsNullOrEmpty(id)).ToList();
            App.AutoSave();
            // 不关闭面板：可以接着改下一个位置。
        }

        private List<Player> CurrentLineupPlayers(Team team)
        {
            return Engine.ResolveXI(team, App.Save.Lineup, App.Save.Tactics);
        }

        private List<string> CurrentLineup()
        {
            Team team = World.Team(App.Save.TeamId);
            return CurrentLineupPlayers(team).Select(p => p.Id).ToList();
        }

        private Color ContrastColor(Color background)
        {
            double luminance = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B);
            return luminance > 150 ? Color.FromArgb(20, 24, 32) : Color.White;
        }
    }
}
