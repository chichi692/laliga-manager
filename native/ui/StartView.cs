using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class StartView : AppView
    {
        private string selectedLeague;
        private string selectedTeam;

        public override string Title { get { return "选择球队"; } }
        public override string Subtitle { get { return "五大联赛 · 96 支球队 · 2026/27 赛季"; } }
        public override string NavKey { get { return "start"; } }

        public StartView(MainForm app) : base(app)
        {
            selectedLeague = app.Save != null ? app.Save.LeagueId : "laliga";
            selectedTeam = app.Save != null ? app.Save.TeamId : null;
            if (selectedTeam == null)
            {
                List<Team> teams = World.TeamsByLeague[selectedLeague];
                if (teams.Count > 0) selectedTeam = teams[0].Id;
            }
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 32;
            ContentHeight = Math.Max(H, 800);

            Theme.Text(g, "FIVE LEAGUES · 2026/27", Theme.FB(8.2f), Theme.Gold, pad, 20);
            Theme.Text(g, "选择你的球队", Theme.FB(26f), Theme.Ink, pad, 52);
            Theme.Text(g, "从 96 支球队里挑一支，开始一个完整赛季。每个决定都会有代价。", Theme.F(9.4f), Theme.Muted, pad, 116);

            bool sacked = App.Save != null && App.Save.Sacked;
            if (App.HasSave && !sacked)
            {
                Rectangle resume = new Rectangle(W - 236, 40, 200, 46);
                bool hover = Hover("resume");
                Theme.Button(g, resume, "继续当前生涯", false, hover, true);
                AddHit("resume", resume, delegate { App.ContinueCareer(); });

                Team saved = App.Save != null ? World.Team(App.Save.TeamId) : null;
                if (saved != null)
                    Theme.Text(g, "上次执教：" + saved.Name + " · 第 " + (App.Save.CurrentRound + 1) + " 轮",
                        Theme.F(8.0f), Theme.Muted, W - 236, 94);
            }
            else if (sacked)
            {
                Theme.Text(g, "上一段生涯已被董事会解雇。选择新球队重新开始。",
                    Theme.F(8.6f), Theme.Red, W - 430, 52);
            }

            DrawLeagueTabs(g, W, 156);
            DrawTeamGrid(g, W, H, 210);
            DrawDetail(g, W, H, 210);
        }

        private void DrawLeagueTabs(Graphics g, int W, int y)
        {
            int x = 32;
            foreach (League league in World.Leagues)
            {
                if (league.Tier > 1) continue;
                int width = 102;
                Rectangle tab = new Rectangle(x, y, width, 38);
                bool active = league.Id == selectedLeague;
                bool hover = Hover("league-" + league.Id);
                if (active)
                {
                    Theme.FillRounded(g, tab, 9, Theme.Gold);
                }
                else
                {
                    Theme.FillRounded(g, tab, 9, hover ? Theme.Panel2 : Theme.Panel);
                    Theme.StrokeRounded(g, tab, 9, Theme.LineSoft, 1);
                }
                Theme.Center(g, league.Short, active ? Theme.FB(9.4f) : Theme.F(9.4f),
                    active ? Color.FromArgb(20, 24, 32) : Theme.Muted, tab);
                string captured = league.Id;
                AddHit("league-" + league.Id, tab, delegate
                {
                    selectedLeague = captured;
                    List<Team> teams = World.TeamsByLeague[captured];
                    if (teams.Count > 0) selectedTeam = teams[0].Id;
                    ResetScroll();
                });
                x += width + 8;
            }

            int count = World.TeamsByLeague[selectedLeague].Count;
            Theme.Text(g, count + " 支球队 · 第 " + (App.Save != null && App.Save.LeagueId == selectedLeague ? App.Save.CurrentRound + 1 : 1) + " 轮开始",
                Theme.F(8.0f), Theme.Dim, x + 10, y + 12);
        }

        private void DrawTeamGrid(Graphics g, int W, int H, int top)
        {
            int pad = 32;
            int detailWidth = 330;
            int gap = 12;
            int gridWidth = W - pad * 2 - detailWidth - 18;
            int columns = gridWidth >= 760 ? 4 : gridWidth >= 580 ? 3 : 2;
            int cardWidth = (gridWidth - gap * (columns - 1)) / columns;
            int cardHeight = 82;
            List<Team> teams = World.TeamsByLeague[selectedLeague];

            for (int i = 0; i < teams.Count; i++)
            {
                int col = i % columns;
                int row = i / columns;
                Rectangle card = new Rectangle(pad + col * (cardWidth + gap), top + row * (cardHeight + gap), cardWidth, cardHeight);
                Team team = teams[i];
                bool selected = team.Id == selectedTeam;
                bool hover = Hover("team-" + team.Id);
                Color fill = selected ? Color.FromArgb(29, 43, 67) : hover ? Theme.Panel2 : Theme.Panel;
                Theme.FillRounded(g, card, 11, fill);
                Theme.StrokeRounded(g, card, 11, selected ? Theme.Gold : Theme.LineSoft, selected ? 1.4f : 1);

                using (SolidBrush accent = new SolidBrush(team.PrimaryColor))
                    g.FillRectangle(accent, card.X, card.Y + 12, 3, card.Height - 24);

                Theme.Shield(g, new Rectangle(card.X + 14, card.Y + 18, 42, 42),
                    team.PrimaryColor, team.SecondaryColor, team.Short, false);
                Theme.Text(g, Theme.Ellipsis(g, team.Short, Theme.FB(10.2f), card.Width - 80), Theme.FB(10.2f), Theme.Ink, card.X + 66, card.Y + 15);
                Theme.Text(g, Theme.Ellipsis(g, team.City + " · " + team.Stadium, Theme.F(7.4f), card.Width - 80), Theme.F(7.4f), Theme.Muted, card.X + 66, card.Y + 35);
                Theme.Text(g, "强度 " + team.Strength, Theme.F(7.4f), Theme.Gold, card.X + 66, card.Y + 53);
                Theme.Text(g, "均分 " + team.AverageOverall.ToString("0.0"), Theme.F(7.4f), Theme.Muted, card.X + 136, card.Y + 53);

                string captured = team.Id;
                AddHit("team-" + team.Id, card, delegate { selectedTeam = captured; });
            }

            int rows = (teams.Count + columns - 1) / columns;
            ContentHeight = Math.Max(ContentHeight, top + rows * (cardHeight + gap) + 20);
        }

        private void DrawDetail(Graphics g, int W, int H, int top)
        {
            Team team = World.Team(selectedTeam);
            if (team == null) return;
            League league = World.LeagueById[team.LeagueId];
            int width = 330;
            int x = W - width - 32;
            int height = Math.Min(560, Math.Max(420, H - top - 32));
            Rectangle panel = new Rectangle(x, top, width, height);
            Theme.Card(g, panel, 14);

            Theme.Text(g, "俱乐部档案", Theme.FB(8.0f), Theme.Gold, x + 22, top + 18);
            Theme.Shield(g, new Rectangle(x + 22, top + 40, 70, 70), team.PrimaryColor, team.SecondaryColor, team.Short, true);
            Theme.Text(g, TextUtil.Short(team.Name, 11), Theme.FB(15f), Theme.Ink, x + 106, top + 42);
            Theme.Text(g, league.Short + " · " + team.City, Theme.F(8.4f), Theme.Muted, x + 106, top + 69);
            Theme.Text(g, team.Stadium, Theme.F(8.4f), Theme.Dim, x + 106, top + 89);

            int y = top + 128;
            Theme.Divider(g, x + 22, y, x + width - 22);
            y += 16;

            DrawInfoRow(g, x + 22, y, "球队强度", team.Strength.ToString(), Theme.Gold);
            y += 28;
            DrawInfoRow(g, x + 22, y, "首发均分", team.AverageOverall.ToString("0.0"), Theme.Ink);
            y += 28;
            DrawInfoRow(g, x + 22, y, "预计转会预算", TextUtil.Money(45 + (int)(team.Strength * 0.8)), Theme.Green);
            y += 28;
            DrawInfoRow(g, x + 22, y, "董事会目标", ObjectiveFor(team), Theme.Ink);
            y += 34;

            Theme.Bar(g, new Rectangle(x + 22, y, width - 44, 6), team.Strength, 100, Theme.Gold);
            y += 22;

            Theme.Text(g, "核心球员", Theme.FB(8.6f), Theme.Ink, x + 22, y);
            y += 22;
            List<Player> stars = team.Players.OrderByDescending(p => p.Overall).Take(4).ToList();
            foreach (Player player in stars)
            {
                Rectangle row = new Rectangle(x + 22, y, width - 44, 30);
                Theme.Position(g, new Rectangle(row.X, row.Y + 5, 30, 19), player.Position);
                Theme.Text(g, TextUtil.Short(player.Name, 10), Theme.F(8.6f), Theme.Ink, row.X + 38, row.Y + 7);
                Theme.Right(g, player.Overall.ToString(), Theme.FB(9.0f), Theme.Gold, new Rectangle(row.Right - 34, row.Y, 34, 30));
                y += 32;
            }

            int buttonY = top + height - 58;
            Rectangle start = new Rectangle(x + 22, buttonY, width - 44, 42);
            Theme.Button(g, start, "开始执教 " + team.Short, true, Hover("start"), true);
            AddHit("start", start, delegate { App.StartCareer(team); });

            if (App.Save != null && App.Save.TeamId == team.Id && !App.Save.Sacked)
            {
                Rectangle resume = new Rectangle(x + 22, buttonY - 46, width - 44, 34);
                Theme.Button(g, resume, "回到当前生涯", false, Hover("resume-here"), true);
                AddHit("resume-here", resume, delegate { App.ContinueCareer(); });
            }
        }

        private void DrawInfoRow(Graphics g, int x, int y, string label, string value, Color color)
        {
            Theme.Text(g, label, Theme.F(8.2f), Theme.Muted, x, y);
            Theme.Right(g, value, Theme.FB(8.6f), color, new Rectangle(x, y, 250, 22));
        }

        private string ObjectiveFor(Team team)
        {
            List<Team> teams = World.TeamsByLeague[team.LeagueId].OrderByDescending(t => t.Strength).ToList();
            int rank = teams.FindIndex(t => t.Id == team.Id) + 1;
            if (rank <= 3) return "争夺冠军";
            if (rank <= 6) return "跻身前四";
            if (rank <= 10) return "进入上半区";
            if (rank <= 15) return "稳居中游";
            return "完成保级";
        }
    }
}
