using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class TableView : AppView
    {
        public override string Title { get { return "积分榜"; } }
        public override string NavKey { get { return "table"; } }

        private string tab = "table";

        public TableView(MainForm app) : base(app) { }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 30;
            ContentHeight = Math.Max(H, 820);
            League league = World.LeagueById[App.Save.LeagueId];
            Team userTeam = World.Team(App.Save.TeamId);
            List<TableRow> table = Engine.BuildTable(World, App.Save);

            Theme.Text(g, "LEAGUE TABLE · " + league.Short + " · " + App.Save.Season + "/" + (App.Save.Season + 1), Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, tab == "table" ? "积分榜" : "数据中心", Theme.FB(23f), Theme.Ink, pad, 42);
            string tableHint = App.Save.Phase == "finished"
                ? "赛季结束 · 最终排名第 " + Career.UserPosition(World, App.Save) + " 名"
                : Career.RoundLabel(App.Save) + " · 赛季进行中";
            Theme.Text(g, tableHint, Theme.F(9.0f), Theme.Muted, pad, 94);

            string[] keys = { "table", "scorers", "assists", "cleansheets", "discipline" };
            string[] labels = { "积分榜", "射手榜", "助攻榜", "零封榜", "纪律榜" };
            for (int i = 0; i < keys.Length; i++)
            {
                Rectangle pill = new Rectangle(pad + i * 106, 116, 96, 34);
                bool active = tab == keys[i];
                Theme.FillRounded(g, pill, 8, active ? UiColor.Alpha(Theme.Gold, 29) : Theme.Panel2);
                Theme.StrokeRounded(g, pill, 8, active ? Theme.Gold : Theme.LineSoft, 1);
                Theme.Center(g, labels[i], active ? Theme.FB(8.8f) : Theme.F(8.6f), active ? Theme.Gold : Theme.Muted, pill);
                string captured = keys[i];
                AddHit("stats-" + captured, pill, delegate { tab = captured; ResetScroll(); });
            }

            if (tab == "table")
            {
                int sideWidth = 326;
                int tableWidth = W - pad * 2 - sideWidth - 18;
                int tableHeight = Math.Max(580, table.Count * 29 + 96);
                RenderTable(g, pad, 166, tableWidth, tableHeight, table, userTeam);
                RenderScorers(g, W - sideWidth - pad, 166, sideWidth, 390);
                RenderZones(g, W - sideWidth - pad, 572, sideWidth, 172, table);
                int tableBottom = 166 + tableHeight;
                int zonesBottom = 572 + 172;
                ContentHeight = Math.Max(ContentHeight, Math.Max(tableBottom, zonesBottom) + 40);
            }
            else
            {
                int rowCount = tab == "cleansheets" ? App.Save.CleanSheets.Count :
                    tab == "scorers" ? App.Save.Scorers.Count :
                    tab == "assists" ? App.Save.Assists.Count : App.Save.YellowCards.Count;
                int rows = Math.Min(20, rowCount);
                int statsHeight = Math.Max(620, 78 + rows * 34 + 30);
                RenderStats(g, pad, 166, W - pad * 2, statsHeight);
                ContentHeight = Math.Max(ContentHeight, 166 + statsHeight + 40);
            }
        }

        private void RenderStats(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            if (tab == "cleansheets")
            {
                Theme.Text(g, "零封榜", Theme.FB(12f), Theme.Ink, x + 24, y + 20);
                Theme.Text(g, "球队防守 · 零封场次", Theme.F(7.8f), Theme.Dim, x + 24, y + 46);
                List<KeyValuePair<string, int>> sheets = App.Save.CleanSheets.OrderByDescending(s => s.Value).Take(20).ToList();
                int rowY = y + 78;
                for (int i = 0; i < sheets.Count; i++)
                {
                    Team team = World.Team(sheets[i].Key);
                    if (team == null) continue;
                    bool user = team.Id == App.Save.TeamId;
                    if (user) Theme.FillRounded(g, new Rectangle(x + 16, rowY - 4, width - 32, 34), 7, Color.FromArgb(35, 50, 78));
                    Theme.Text(g, (i + 1).ToString(), Theme.F(8.4f), i == 0 ? Theme.Gold : Theme.Dim, x + 24, rowY + 3);
                    Theme.Shield(g, new Rectangle(x + 54, rowY + 1, 24, 24), team.PrimaryColor, team.SecondaryColor, team.Short, false);
                    Theme.Text(g, team.Name, user ? Theme.FB(9.6f) : Theme.F(9.6f), user ? Theme.Ink : Theme.Muted, x + 92, rowY + 4);
                    Theme.Right(g, sheets[i].Value + " 场零封", Theme.FB(10f), i == 0 ? Theme.Gold : Theme.Ink,
                        new Rectangle(x + width - 180, rowY, 154, 28));
                    rowY += 34;
                }
                if (sheets.Count == 0) Theme.Text(g, "还没有零封数据", Theme.F(9f), Theme.Dim, x + 24, y + 86);
                return;
            }

            string title = tab == "scorers" ? "射手榜" : tab == "assists" ? "助攻榜" : "纪律榜";
            string sub = tab == "scorers" ? "联赛进球 · 实时更新" : tab == "assists" ? "联赛助攻 · 实时更新" : "黄牌 / 红牌";
            Theme.Text(g, title, Theme.FB(12f), Theme.Ink, x + 24, y + 20);
            Theme.Text(g, sub, Theme.F(7.8f), Theme.Dim, x + 24, y + 46);

            Dictionary<string, int> stats = tab == "scorers" ? App.Save.Scorers : tab == "assists" ? App.Save.Assists : App.Save.YellowCards;
            List<KeyValuePair<string, int>> rows = stats.OrderByDescending(s => s.Value).Take(20).ToList();
            int lineY = y + 78;
            for (int i = 0; i < rows.Count; i++)
            {
                Player player = World.Player(rows[i].Key);
                if (player == null) continue;
                Team team = World.Team(player.TeamId);
                bool user = player.TeamId == App.Save.TeamId;
                if (user) Theme.FillRounded(g, new Rectangle(x + 16, lineY - 4, width - 32, 34), 7, Color.FromArgb(35, 50, 78));
                Theme.Text(g, (i + 1).ToString(), Theme.F(8.4f), i == 0 ? Theme.Gold : Theme.Dim, x + 24, lineY + 3);
                Theme.Position(g, new Rectangle(x + 54, lineY + 2, 34, 20), player.Position);
                Theme.Text(g, player.Name, user ? Theme.FB(9.4f) : Theme.F(9.4f), user ? Theme.Ink : Theme.Muted, x + 96, lineY + 4);
                Theme.Text(g, team != null ? team.Short : "", Theme.F(7.6f), Theme.Dim, x + 96, lineY + 19);
                string value = rows[i].Value + (tab == "scorers" ? " 球" : tab == "assists" ? " 助" : " 黄");
                if (tab == "discipline")
                {
                    int reds;
                    App.Save.RedCards.TryGetValue(player.Id, out reds);
                    value = "黄 " + rows[i].Value + " · 红 " + reds;
                }
                Theme.Right(g, value, Theme.FB(9.6f), i == 0 ? Theme.Gold : Theme.Ink,
                    new Rectangle(x + width - 200, lineY, 174, 28));
                lineY += 34;
            }
            if (rows.Count == 0) Theme.Text(g, "还没有数据", Theme.F(9f), Theme.Dim, x + 24, y + 86);
        }

        private void RenderTable(Graphics g, int x, int y, int width, int height, List<TableRow> table, Team userTeam)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "排名", Theme.FB(8.0f), Theme.Gold, x + 20, y + 18);
            Theme.Text(g, "蓝=欧冠区 · 绿=欧联区 · 红=降级区", Theme.F(7.4f), Theme.Dim, x + 74, y + 18);
            DrawZoneChip(g, x + width - 270, y + 13, Theme.Blue, "欧冠 1-4");
            DrawZoneChip(g, x + width - 176, y + 13, Theme.Green, "欧联 5-6");
            DrawZoneChip(g, x + width - 82, y + 13, Theme.Red, "降级");

            int rowY = y + 58;
            int[] cols = ColumnPositions(x, width);
            Theme.Text(g, "#", Theme.F(7.2f), Theme.Dim, cols[0], rowY);
            Theme.Text(g, "球队", Theme.F(7.2f), Theme.Dim, cols[1], rowY);
            Theme.Text(g, "场", Theme.F(7.2f), Theme.Dim, cols[2], rowY);
            Theme.Text(g, "胜", Theme.F(7.2f), Theme.Dim, cols[3], rowY);
            Theme.Text(g, "平", Theme.F(7.2f), Theme.Dim, cols[4], rowY);
            Theme.Text(g, "负", Theme.F(7.2f), Theme.Dim, cols[5], rowY);
            Theme.Text(g, "进", Theme.F(7.2f), Theme.Dim, cols[6], rowY);
            Theme.Text(g, "失", Theme.F(7.2f), Theme.Dim, cols[7], rowY);
            Theme.Text(g, "净", Theme.F(7.2f), Theme.Dim, cols[8], rowY);
            Theme.Text(g, "分", Theme.F(7.2f), Theme.Dim, cols[9], rowY);
            if (width >= 780) Theme.Text(g, "近 5 场", Theme.F(7.2f), Theme.Dim, cols[10], rowY);
            Theme.Divider(g, x + 18, rowY + 20, x + width - 18);
            rowY += 28;

            for (int i = 0; i < table.Count; i++)
            {
                TableRow row = table[i];
                Team team = World.Team(row.TeamId);
                bool user = row.TeamId == userTeam.Id;
                Rectangle rowRect = new Rectangle(x + 12, rowY - 4, width - 24, 30);
                bool ucl = i < 4;
                bool uel = i >= 4 && i < 6;
                bool drop = i >= table.Count - 3;
                Color zone = ucl ? Theme.Blue : uel ? Theme.Green : drop ? Theme.Red : Theme.Line;
                if (ucl) Theme.FillRounded(g, rowRect, 7, Color.FromArgb(24, 74, 140, 190));
                else if (uel) Theme.FillRounded(g, rowRect, 7, Color.FromArgb(20, 50, 150, 110));
                else if (drop) Theme.FillRounded(g, rowRect, 7, Color.FromArgb(26, 170, 50, 60));
                if (user) Theme.FillRounded(g, rowRect, 7, Color.FromArgb(52, 66, 98, 170));
                Theme.FillRounded(g, new Rectangle(x + 18, rowY + 4, 3, 16), 1, zone);

                Theme.Text(g, (i + 1).ToString(), Theme.F(8.4f), user ? Theme.Gold : Theme.Muted, cols[0], rowY + 2);
                Theme.Shield(g, new Rectangle(x + 46, rowY + 2, 22, 22), team.PrimaryColor, team.SecondaryColor, team.Short, false);
                Theme.Text(g, TextUtil.Short(team.Short, 8), user ? Theme.FB(9.0f) : Theme.F(9.0f),
                    user ? Theme.Ink : Theme.Muted, cols[1] + 30, rowY + 2);

                Theme.Center(g, row.Played.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[2] - 8, rowY, 34, 24));
                Theme.Center(g, row.Won.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[3] - 8, rowY, 34, 24));
                Theme.Center(g, row.Drawn.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[4] - 8, rowY, 34, 24));
                Theme.Center(g, row.Lost.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[5] - 8, rowY, 34, 24));
                Theme.Center(g, row.GoalsFor.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[6] - 8, rowY, 34, 24));
                Theme.Center(g, row.GoalsAgainst.ToString(), Theme.F(8.2f), Theme.Muted, new Rectangle(cols[7] - 8, rowY, 34, 24));
                Theme.Center(g, row.GoalDifference.ToString("+0;-0;0"), Theme.F(8.2f), row.GoalDifference > 0 ? Theme.Green : row.GoalDifference < 0 ? Theme.Red : Theme.Muted,
                    new Rectangle(cols[8] - 10, rowY, 38, 24));
                Theme.Center(g, row.Points.ToString(), Theme.FB(9.2f), user ? Theme.Gold : Theme.Ink, new Rectangle(cols[9] - 8, rowY, 34, 24));

                if (width >= 780)
                {
                    List<string> form = Engine.RecentForm(World, App.Save, row.TeamId, 5);
                    for (int f = 0; f < 5; f++)
                    {
                        Rectangle badge = new Rectangle(cols[10] + f * 18, rowY + 4, 15, 15);
                        if (f < form.Count) Theme.FormBadge(g, badge, form[f]);
                        else Theme.FillRounded(g, badge, 5, Color.FromArgb(22, 35, 56));
                    }
                }
                rowY += 29;
                if (i == 3 && i < table.Count - 1)
                {
                    Theme.Divider(g, x + 18, rowY - 1, x + width - 18);
                    Theme.Text(g, "欧冠资格线", Theme.F(6.2f), Theme.Blue, x + width - 92, rowY - 12);
                }
                else if (i == 5 && i < table.Count - 1)
                {
                    Theme.Divider(g, x + 18, rowY - 1, x + width - 18);
                    Theme.Text(g, "欧联资格线", Theme.F(6.2f), Theme.Green, x + width - 92, rowY - 12);
                }
                else if (i == table.Count - 4)
                {
                    Theme.Divider(g, x + 18, rowY - 1, x + width - 18);
                    Theme.Text(g, "降级线", Theme.F(6.2f), Theme.Red, x + width - 92, rowY - 12);
                }
            }
        }

        private void DrawZoneChip(Graphics g, int x, int y, Color color, string label)
        {
            Theme.FillRounded(g, new Rectangle(x, y + 5, 7, 7), 3, color);
            Theme.Text(g, label, Theme.F(6.8f), Theme.Dim, x + 12, y);
        }

        private int[] ColumnPositions(int x, int width)
        {
            int teamWidth = Math.Min(230, Math.Max(160, width - 560));
            int start = x + 18;
            int[] cols = new int[11];
            cols[0] = start;
            cols[1] = start + 24;
            cols[2] = cols[1] + teamWidth;
            for (int i = 3; i <= 9; i++) cols[i] = cols[i - 1] + 42;
            cols[10] = Math.Min(x + width - 112, cols[9] + 48);
            return cols;
        }

        private void RenderScorers(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "射手榜", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "联赛进球 · 实时更新", Theme.F(7.4f), Theme.Dim, x + 20, y + 38);

            List<KeyValuePair<string, int>> scorers = App.Save.Scorers.OrderByDescending(s => s.Value).Take(10).ToList();
            int rowY = y + 62;
            for (int i = 0; i < scorers.Count; i++)
            {
                Player player = World.Player(scorers[i].Key);
                if (player == null) continue;
                Team team = World.Team(player.TeamId);
                Theme.Text(g, (i + 1).ToString(), Theme.F(8.0f), i == 0 ? Theme.Gold : Theme.Dim, x + 20, rowY + 2);
                Theme.Position(g, new Rectangle(x + 38, rowY, 28, 18), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 9), Theme.F(8.6f), i == 0 ? Theme.Ink : Theme.Muted, x + 74, rowY + 1);
                Theme.Text(g, TextUtil.Short(team.Short, 6), Theme.F(7.4f), Theme.Dim, x + 74, rowY + 16);
                Theme.Right(g, scorers[i].Value + " 球", Theme.FB(9.0f), i == 0 ? Theme.Gold : Theme.Ink,
                    new Rectangle(x + width - 80, rowY, 58, 24));
                rowY += 32;
            }

            if (scorers.Count == 0)
                Theme.Text(g, "还没有进球数据", Theme.F(8.4f), Theme.Dim, x + 20, y + 76);
        }

        private void RenderZones(Graphics g, int x, int y, int width, int height, List<TableRow> table)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "赛季规则", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            int rowY = y + 52;
            DrawLegend(g, x + 20, rowY, Theme.Blue, "欧冠资格", "第 1 - 4 名");
            rowY += 30;
            DrawLegend(g, x + 20, rowY, Theme.Green, "欧联资格", "第 5 - 6 名");
            rowY += 30;
            DrawLegend(g, x + 20, rowY, Theme.Red, "降级区", "第 " + (table.Count - 2) + " - " + table.Count + " 名");
            rowY += 34;
            Theme.Divider(g, x + 20, rowY, x + width - 20);
            Theme.Text(g, "你的球队目前第 " + Career.UserPosition(World, App.Save) + " 名。",
                Theme.F(8.0f), Theme.Muted, x + 20, rowY + 12);
        }

        private void DrawLegend(Graphics g, int x, int y, Color color, string label, string value)
        {
            Theme.FillRounded(g, new Rectangle(x, y + 4, 8, 8), 4, color);
            Theme.Text(g, label, Theme.F(8.2f), Theme.Muted, x + 18, y);
            Theme.Right(g, value, Theme.F(8.0f), Theme.Dim, new Rectangle(x, y, 240, 22));
        }
    }
}
