using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class YouthView : AppView
    {
        private string tab = "academy";
        private string assigningScoutId = "";

        public override string Title { get { return "青训营"; } }
        public override string NavKey { get { return "youth"; } }

        public YouthView(MainForm app) : base(app)
        {
            ClubEngine.EnsureScoutCandidates(app.Save);
        }

        public void OpenScoutTabForTest()
        {
            tab = "scouts";
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int pad = 30;
            ContentHeight = Math.Max(Height, 920);
            Team team = World.Team(App.Save.TeamId);

            Theme.Text(g, "YOUTH & SCOUTING · " + World.LeagueById[App.Save.LeagueId].Short, Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "青训与球探", Theme.FB(23f), Theme.Ink, pad, 42);
            Theme.Text(g, "青训营产出小将，球探网络从世界各地带回被低估的年轻人。", Theme.F(9.0f), Theme.Muted, pad, 94);

            DrawTabs(g, pad, 122);
            if (tab == "academy") RenderAcademy(g, pad, 176, W - pad * 2, team);
            else RenderScouts(g, pad, 176, W - pad * 2, team);
        }

        private void DrawTabs(Graphics g, int x, int y)
        {
            string[] keys = { "academy", "scouts" };
            string[] labels = { "青训营", "球探网络" };
            int cx = x;
            for (int i = 0; i < keys.Length; i++)
            {
                Rectangle pill = new Rectangle(cx, y, 110, 36);
                bool active = tab == keys[i];
                Theme.FillRounded(g, pill, 9, active ? Theme.Panel3 : Theme.Panel);
                Theme.StrokeRounded(g, pill, 9, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, labels[i], active ? Theme.FB(9.2f) : Theme.F(9.2f), active ? Theme.Ink : Theme.Muted, pill);
                string captured = keys[i];
                AddHit("tab-" + keys[i], pill, delegate { tab = captured; ResetScroll(); });
                cx += 118;
            }
        }

        /* ------------------------------------------------------------------ */
        /* 青训营                                                              */
        /* ------------------------------------------------------------------ */

        private void RenderAcademy(Graphics g, int x, int y, int width, Team team)
        {
            int cardWidth = (width - 36) / 3;
            DrawSummary(g, x, y, cardWidth, "青训等级", "Lv." + App.Save.YouthLevel, Theme.Gold);
            DrawSummary(g, x + cardWidth + 18, y, cardWidth, "待提拔", App.Save.Youth.Count + " 人", Theme.Ink);
            DrawSummary(g, x + (cardWidth + 18) * 2, y, cardWidth, "球探苗子",
                App.Save.ScoutProspects.Count + " 人", Theme.Green);

            int infoY = y + 102;
            Rectangle info = new Rectangle(x, infoY, width, 96);
            Theme.Card(g, info, 13);
            Theme.Text(g, "青训主管的建议", Theme.FB(9.6f), Theme.Ink, x + 20, infoY + 16);
            Theme.Text(g, "年轻球员的潜力比当前能力更重要。能力 60 左右、潜力 80+ 的小将值得给一线队机会。",
                Theme.F(8.2f), Theme.Muted, x + 20, infoY + 42);
            Theme.Text(g, "每年赛季开始时自动补充 3 名小将；升级青训营会提高下一届的质量。",
                Theme.F(7.6f), Theme.Dim, x + 20, infoY + 64);

            Rectangle upgrade = new Rectangle(x + width - 190, infoY + 26, 160, 40);
            bool canUpgrade = App.Save.YouthLevel < 5;
            Theme.Button(g, upgrade, canUpgrade ? "升级青训营" : "青训营已满级", false, Hover("upgrade"), canUpgrade);
            AddHit("upgrade", upgrade, Upgrade);
            if (canUpgrade)
                Theme.Text(g, "费用：" + ClubEngine.Money(12 + App.Save.YouthLevel * 8), Theme.F(7.4f), Theme.Dim,
                    x + width - 190, infoY + 70);

            int listY = y + 218;
            List<Player> youth = App.Save.Youth.OrderByDescending(p => ClubEngine.PotentialFor(App.Save, p)).ToList();
            int height = Math.Max(380, youth.Count * 72 + 92);
            Rectangle card = new Rectangle(x, listY, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "青训名单", Theme.FB(10.5f), Theme.Ink, x + 20, listY + 18);
            Theme.Text(g, "潜力是本作最重要的年轻球员指标。", Theme.F(7.2f), Theme.Dim, x + 20, listY + 44);

            if (youth.Count == 0)
            {
                Theme.Text(g, "青训营暂时没有球员，下个赛季开始时会补充新一届。", Theme.F(8.6f), Theme.Dim, x + 20, listY + 80);
                ContentHeight = Math.Max(ContentHeight, listY + height + 20);
                return;
            }

            int rowY = listY + 72;
            foreach (Player player in youth)
            {
                Rectangle row = new Rectangle(x + 12, rowY, width - 24, 60);
                Theme.FillRounded(g, row, 8, Color.FromArgb(14, 24, 40));
                Theme.Position(g, new Rectangle(row.X + 16, row.Y + 18, 38, 22), player.Position);
                Theme.Text(g, player.Name, Theme.FB(10f), Theme.Ink, row.X + 68, row.Y + 8);
                Theme.Text(g, player.Age + " 岁 · 当前能力 " + player.Overall + " · 年薪 " + TextUtil.Money(ClubEngine.PlayerWage(player)),
                    Theme.F(7.8f), Theme.Muted, row.X + 68, row.Y + 30);
                int potential = ClubEngine.PotentialFor(App.Save, player);
                Theme.Text(g, "潜力 " + potential, Theme.FB(10f), potential >= 82 ? Theme.Gold : Theme.Muted, row.X + 328, row.Y + 16);
                Theme.Bar(g, new Rectangle(row.X + 328, row.Y + 39, 150, 6), potential, 100,
                    potential >= 82 ? Theme.Gold : Theme.Green);
                Theme.Text(g, "青训出品", Theme.F(7.4f), Theme.Dim, row.X + 520, row.Y + 20);

                Rectangle promote = new Rectangle(row.Right - 110, row.Y + 16, 90, 28);
                Theme.Button(g, promote, "提拔", true, Hover("promote-" + player.Id), true);
                string captured = player.Id;
                AddHit("promote-" + player.Id, promote, delegate { Promote(captured); });
                rowY += 72;
            }
            ContentHeight = Math.Max(ContentHeight, listY + height + 20);
        }

        private void DrawSummary(Graphics g, int x, int y, int width, string label, string value, Color color)
        {
            Rectangle card = new Rectangle(x, y, width, 82);
            Theme.Card(g, card, 12);
            Theme.Text(g, label, Theme.F(7.8f), Theme.Muted, x + 16, y + 14);
            Theme.Text(g, value, Theme.FB(16f), color, x + 16, y + 36);
        }

        private void Upgrade()
        {
            string result = ClubEngine.UpgradeYouth(App.Save);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        private void Promote(string playerId)
        {
            Player player = App.Save.Youth.FirstOrDefault(p => p.Id == playerId);
            if (player == null) return;
            string result = ClubEngine.PromoteYouth(World, App.Save, player);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        /* ------------------------------------------------------------------ */
        /* 球探网络                                                            */
        /* ------------------------------------------------------------------ */

        private void RenderScouts(Graphics g, int x, int y, int width, Team team)
        {
            int gap = 12;
            int cardWidth = (width - gap * 3) / 4;
            DrawSummary(g, x, y, cardWidth, "在职球探", App.Save.Scouts.Count + " 人", Theme.Gold);
            DrawSummary(g, x + cardWidth + gap, y, cardWidth, "候选球探", App.Save.ScoutCandidates.Count + " 人", Theme.Ink);
            DrawSummary(g, x + (cardWidth + gap) * 2, y, cardWidth, "待签苗子", App.Save.ScoutProspects.Count + " 人", Theme.Green);
            DrawSummary(g, x + (cardWidth + gap) * 3, y, cardWidth, "青训预算", TextUtil.Money(App.Save.Budget), Theme.Gold);

            int half = (width - 16) / 2;
            int top = y + 104;
            RenderMyScouts(g, x, top, half, 360);
            RenderCandidates(g, x + half + 16, top, width - half - 16, 360);
            RenderProspects(g, x, top + 378, width, 500);
            ContentHeight = Math.Max(ContentHeight, top + 900);
        }

        private void RenderMyScouts(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "我的球探", Theme.FB(10.2f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "派遣后 3 轮带回一份地区小将报告。", Theme.F(7.2f), Theme.Dim, x + 20, y + 44);
            if (App.Save.Scouts.Count == 0)
            {
                Theme.Text(g, "还没有雇佣球探。右侧市场可以签约。", Theme.F(8.4f), Theme.Dim, x + 20, y + 84);
                return;
            }
            int rowY = y + 72;
            foreach (Scout scout in App.Save.Scouts)
            {
                Rectangle row = new Rectangle(x + 12, rowY, width - 24, 54);
                Theme.FillRounded(g, row, 8, Theme.Panel2);
                Theme.Text(g, scout.Name, Theme.FB(8.8f), Theme.Ink, row.X + 14, row.Y + 8);
                Theme.Text(g, "Lv." + scout.Level + " · " + NameGenerator.RegionLabel(scout.Region) + " · 周薪 " + TextUtil.Money(scout.Wage),
                    Theme.F(7.2f), Theme.Muted, row.X + 14, row.Y + 29);
                string status = scout.AssignmentRounds > 0 ? "考察中 " + scout.AssignmentRounds + " 轮" : "待命";
                Theme.Text(g, status, Theme.F(7.4f), scout.AssignmentRounds > 0 ? Theme.Gold : Theme.Green, row.X + width - 190, row.Y + 8);
                Rectangle assign = new Rectangle(row.Right - 96, row.Y + 13, 78, 26);
                Theme.Button(g, assign, "派遣", false, Hover("assign-" + scout.Id), scout.AssignmentRounds == 0);
                string captured = scout.Id;
                AddHit("assign-" + scout.Id, assign, delegate { assigningScoutId = captured; });
                rowY += 60;
            }
        }

        private void RenderCandidates(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "候选球探", Theme.FB(10.2f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "签约后可以派往全球六个地区。", Theme.F(7.2f), Theme.Dim, x + 20, y + 44);
            int rowY = y + 72;
            foreach (Scout scout in App.Save.ScoutCandidates.Take(4))
            {
                Rectangle row = new Rectangle(x + 12, rowY, width - 24, 54);
                Theme.FillRounded(g, row, 8, Theme.Panel2);
                Theme.Text(g, scout.Name, Theme.FB(8.8f), Theme.Ink, row.X + 14, row.Y + 8);
                Theme.Text(g, "Lv." + scout.Level + " · " + scout.Specialty + " · " + NameGenerator.RegionLabel(scout.Region),
                    Theme.F(7.2f), Theme.Muted, row.X + 14, row.Y + 29);
                Rectangle hire = new Rectangle(row.Right - 96, row.Y + 13, 78, 26);
                Theme.Button(g, hire, "雇佣", true, Hover("hire-" + scout.Id), true);
                string captured = scout.Id;
                AddHit("hire-" + scout.Id, hire, delegate { Hire(captured); });
                rowY += 60;
            }
        }

        private void RenderProspects(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, Math.Max(height, 260));
            Theme.Card(g, card, 14);
            Theme.Text(g, "球探报告", Theme.FB(10.2f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "球探从海外带回来的年轻人，可以花 2M 签入青训营。", Theme.F(7.2f), Theme.Dim, x + 20, y + 44);
            if (App.Save.ScoutProspects.Count == 0)
            {
                Theme.Text(g, "还没有报告。派遣球探后等待 3 轮。", Theme.F(8.4f), Theme.Dim, x + 20, y + 84);
                return;
            }
            int rowY = y + 72;
            foreach (Player player in App.Save.ScoutProspects.Take(6))
            {
                Rectangle row = new Rectangle(x + 12, rowY, width - 24, 54);
                Theme.FillRounded(g, row, 8, Theme.Panel2);
                Theme.Position(g, new Rectangle(row.X + 14, row.Y + 16, 36, 21), player.Position);
                Theme.Text(g, player.Name, Theme.FB(8.8f), Theme.Ink, row.X + 64, row.Y + 8);
                Theme.Text(g, player.Age + " 岁 · 能力 " + player.Overall + " · 潜力 " + ClubEngine.PotentialFor(App.Save, player),
                    Theme.F(7.4f), Theme.Muted, row.X + 64, row.Y + 29);
                Theme.Text(g, player.TeamId == "scout" ? "海外球探" : "球探推荐", Theme.F(7.2f), Theme.Dim, row.X + 380, row.Y + 15);
                Rectangle sign = new Rectangle(row.Right - 110, row.Y + 13, 92, 26);
                Theme.Button(g, sign, "签入青训", true, Hover("signprospect-" + player.Id), true);
                string captured = player.Id;
                AddHit("signprospect-" + player.Id, sign, delegate { SignProspect(captured); });
                rowY += 60;
            }
        }

        private void Hire(string scoutId)
        {
            string result = ClubEngine.HireScout(App.Save, scoutId);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        private void SignProspect(string playerId)
        {
            string result = ClubEngine.SignProspect(App.Save, playerId);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }

        protected override void RenderFixed(Graphics g)
        {
            OverlayActive = !string.IsNullOrEmpty(assigningScoutId);
            if (!OverlayActive) return;
            Theme.DimScreen(g, new Rectangle(0, 0, Width, Height));
            int width = 540;
            int height = 390;
            int x = (Width - width) / 2;
            int y = (Height - height) / 2;
            Rectangle panel = new Rectangle(x, y, width, height);
            Theme.FillRounded(g, panel, 16, Theme.Panel);
            Theme.StrokeRounded(g, panel, 16, Theme.Gold, 1.2f);
            Scout scout = App.Save.Scouts.FirstOrDefault(s => s.Id == assigningScoutId);
            Theme.Text(g, "SCOUT ASSIGNMENT", Theme.FB(8.0f), Theme.Gold, x + 26, y + 22);
            Theme.Text(g, "派遣球探", Theme.FB(17f), Theme.Ink, x + 26, y + 44);
            Theme.Text(g, scout != null ? scout.Name + " · 3 轮后带回报告" : "", Theme.F(8.4f), Theme.Muted, x + 26, y + 82);
            for (int i = 0; i < ClubEngine.ScoutRegionKeys.Length; i++)
            {
                string key = ClubEngine.ScoutRegionKeys[i];
                Rectangle region = new Rectangle(x + 26 + (i % 2) * 248, y + 112 + (i / 2) * 62, 232, 48);
                Theme.FillRounded(g, region, 9, Theme.Panel2);
                Theme.StrokeRounded(g, region, 9, Theme.LineSoft, 1);
                Theme.Text(g, NameGenerator.RegionLabel(key), Theme.FB(9.2f), Theme.Ink, region.X + 16, region.Y + 14);
                string captured = key;
                AddHit("region-" + key, region, delegate { Assign(captured); }, true);
            }
            Rectangle close = new Rectangle(x + width - 96, y + height - 48, 70, 30);
            Theme.GhostButton(g, close, "取消", Hover("close-assign"));
            AddHit("close-assign", close, delegate { assigningScoutId = ""; }, true);
        }

        private void Assign(string region)
        {
            string scoutId = assigningScoutId;
            assigningScoutId = "";
            string result = ClubEngine.AssignScout(App.Save, scoutId, region);
            App.AutoSave();
            App.ShowToast(result);
            Invalidate();
        }
    }
}
