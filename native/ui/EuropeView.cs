using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class EuropeView : AppView
    {
        public override string Title { get { return "欧冠"; } }
        public override string NavKey { get { return "europe"; } }

        public EuropeView(MainForm app) : base(app) { }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int pad = 30;
            League league = World.LeagueById[App.Save.LeagueId];
            ContentHeight = Math.Max(Height, 920);

            bool knockout = App.Save.Europe != null && App.Save.Europe.Knockout != null && App.Save.Europe.Knockout.Count > 0;
            Theme.Text(g, knockout ? "CHAMPIONS LEAGUE · 淘汰赛" : "CHAMPIONS LEAGUE · 36 队联赛阶段", Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "欧冠", Theme.FB(23f), Theme.Ink, pad, 42);
            Theme.Text(g, "8 场联赛阶段 · 前 8 名直通 16 强 · 第 9-24 名进入附加赛 · 胜者晋级 16 强", Theme.F(9.0f), Theme.Muted, pad, 94);

            if (App.Save.Europe == null || !App.Save.Europe.Active)
            {
                Rectangle card = new Rectangle(pad, 140, W - pad * 2, 180);
                Theme.Card(g, card, 14);
                Theme.Text(g, "未获得欧冠资格", Theme.FB(18f), Theme.Ink, pad + 24, 176);
                Theme.Text(g, "你的球队没有进入本赛季 36 队联赛阶段。联赛排名前 6 的球队可以获得资格。",
                    Theme.F(9.0f), Theme.Muted, pad + 24, 214);
                Theme.Text(g, "当前联赛排名：" + Career.UserPosition(World, App.Save) + " / " + World.TeamsByLeague[App.Save.LeagueId].Count,
                    Theme.F(8.6f), Theme.Gold, pad + 24, 246);
                return;
            }

            List<TableRow> table = EuropeEngine.Table(World, App.Save);
            int leftWidth = (int)((W - pad * 2) * 0.62);
            RenderTable(g, pad, 136, leftWidth, table);
            RenderSide(g, pad + leftWidth + 16, 136, W - pad * 2 - leftWidth - 16, table);
            int koY = 136 + Math.Max(560, table.Count * 27 + 100) + 18;
            if (App.Save.Europe.Knockout.Count > 0) RenderKnockout(g, pad, koY, W - pad * 2, App.Save.Europe);
        }

        private void RenderTable(Graphics g, int x, int y, int width, List<TableRow> table)
        {
            int height = Math.Max(560, table.Count * 27 + 100);
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, App.Save.Europe.Knockout.Count > 0 ? "联赛阶段最终排名" : "联赛阶段积分榜", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "前 8 名直通 16 强 · 第 9-24 名进入附加赛，胜者晋级 16 强", Theme.F(7.2f), Theme.Dim, x + 20, y + 44);

            int rowY = y + 72;
            Theme.Text(g, "#", Theme.F(7.0f), Theme.Dim, x + 20, rowY);
            Theme.Text(g, "球队", Theme.F(7.0f), Theme.Dim, x + 46, rowY);
            Theme.Text(g, "场", Theme.F(7.0f), Theme.Dim, x + width - 210, rowY);
            Theme.Text(g, "胜", Theme.F(7.0f), Theme.Dim, x + width - 178, rowY);
            Theme.Text(g, "平", Theme.F(7.0f), Theme.Dim, x + width - 146, rowY);
            Theme.Text(g, "负", Theme.F(7.0f), Theme.Dim, x + width - 114, rowY);
            Theme.Text(g, "净", Theme.F(7.0f), Theme.Dim, x + width - 78, rowY);
            Theme.Text(g, "分", Theme.F(7.0f), Theme.Dim, x + width - 42, rowY);
            Theme.Divider(g, x + 18, rowY + 20, x + width - 18);
            rowY += 28;

            for (int i = 0; i < table.Count; i++)
            {
                TableRow row = table[i];
                Team team = World.Team(row.TeamId);
                bool user = row.TeamId == App.Save.TeamId;
                if (user) Theme.FillRounded(g, new Rectangle(x + 12, rowY - 3, width - 24, 26), 6, Color.FromArgb(34, 50, 78));
                Color zone = i < 8 ? Theme.Green : i < 24 ? Theme.Blue : Theme.Dim;
                Theme.FillRounded(g, new Rectangle(x + 20, rowY + 4, 3, 14), 1, zone);
                Theme.Text(g, (i + 1).ToString(), Theme.F(7.8f), user ? Theme.Gold : Theme.Muted, x + 27, rowY + 2);
                Theme.Shield(g, new Rectangle(x + 48, rowY + 2, 19, 19), team.PrimaryColor, team.SecondaryColor, team.Short, false);
                Theme.Text(g, TextUtil.Short(team.Short, 9), user ? Theme.FB(8.8f) : Theme.F(8.8f), user ? Theme.Ink : Theme.Muted, x + 74, rowY + 2);
                Theme.Center(g, row.Played.ToString(), Theme.F(7.8f), Theme.Muted, new Rectangle(x + width - 216, rowY, 32, 22));
                Theme.Center(g, row.Won.ToString(), Theme.F(7.8f), Theme.Muted, new Rectangle(x + width - 184, rowY, 32, 22));
                Theme.Center(g, row.Drawn.ToString(), Theme.F(7.8f), Theme.Muted, new Rectangle(x + width - 152, rowY, 32, 22));
                Theme.Center(g, row.Lost.ToString(), Theme.F(7.8f), Theme.Muted, new Rectangle(x + width - 120, rowY, 32, 22));
                Theme.Center(g, row.GoalDifference.ToString("+0;-0;0"), Theme.F(7.8f), Theme.Muted, new Rectangle(x + width - 84, rowY, 34, 22));
                Theme.Center(g, row.Points.ToString(), Theme.FB(8.8f), user ? Theme.Gold : Theme.Ink, new Rectangle(x + width - 46, rowY, 34, 22));
                rowY += 27;
            }
            ContentHeight = Math.Max(ContentHeight, y + height + 20);
        }

        private void RenderKnockout(Graphics g, int x, int y, int width, EuropeState state)
        {
            int rows = state.Knockout.Count;
            Rectangle card = new Rectangle(x, y, width, 54 + rows * 28);
            Theme.Card(g, card, 14);
            Theme.Text(g, "淘汰赛", Theme.FB(10.5f), Theme.Ink, x + 20, y + 16);
            Theme.Text(g, "附加赛 → 1/8 → 1/4 → 半决赛 → 决赛", Theme.F(7.2f), Theme.Dim, x + 90, y + 17);
            int rowY = y + 46;
            foreach (Fixture tie in state.Knockout.OrderBy(f => f.Round))
            {
                Team home = World.Team(tie.HomeId);
                Team away = World.Team(tie.AwayId);
                bool user = tie.Involves(App.Save.TeamId);
                if (user) Theme.FillRounded(g, new Rectangle(x + 12, rowY - 2, width - 24, 24), 6, Color.FromArgb(35, 50, 78));
                Theme.Text(g, EuropeEngine.StageLabel(tie.Round), Theme.F(7.2f), Theme.Dim, x + 20, rowY + 2);
                Theme.Text(g, home != null ? home.Short : "", Theme.F(8.0f), user ? Theme.Ink : Theme.Muted, x + 110, rowY + 1);
                string score = tie.Played ? tie.HomeGoals + " - " + tie.AwayGoals : "vs";
                if (tie.Played && tie.ExtraTimePlayed) score += " 加时 " + tie.HomeExtraGoals + "-" + tie.AwayExtraGoals;
                if (tie.Played && tie.HomePenalties > 0) score += " 点球 " + tie.HomePenalties + "-" + tie.AwayPenalties;
                Theme.Center(g, score, Theme.FB(8.2f), tie.Played ? Theme.Ink : Theme.Dim,
                    new Rectangle(x + width / 2 - 50, rowY - 2, 100, 22));
                Theme.Text(g, away != null ? away.Short : "", Theme.F(8.0f), user ? Theme.Ink : Theme.Muted, x + width / 2 + 70, rowY + 1);
                rowY += 28;
            }
            ContentHeight = Math.Max(ContentHeight, y + card.Height + 20);
        }

        private void RenderSide(Graphics g, int x, int y, int width, List<TableRow> table)
        {
            Fixture next = EuropeEngine.UserFixture(World, App.Save);
            Rectangle card = new Rectangle(x, y, width, 220);
            Theme.Card(g, card, 14);
            Theme.Text(g, "下一场欧冠", Theme.FB(10.0f), Theme.Ink, x + 20, y + 18);
            if (next == null)
            {
                Theme.Text(g, App.Save.Europe.Finished ? "欧冠已结束" : "没有待踢比赛", Theme.FB(13f), Theme.Gold, x + 20, y + 56);
                Theme.Text(g, App.Save.Europe.Finished && !string.IsNullOrEmpty(App.Save.Europe.Champion)
                    ? "冠军：" + (World.Team(App.Save.Europe.Champion) != null ? World.Team(App.Save.Europe.Champion).Name : App.Save.Europe.Champion)
                    : "最终排名第 " + EuropeEngine.UserPosition(World, App.Save) + " 名",
                    Theme.F(8.4f), Theme.Muted, x + 20, y + 86);
            }
            else
            {
                bool home = next.HomeId == App.Save.TeamId;
                Team opponent = World.Team(home ? next.AwayId : next.HomeId);
                UserMatchInfo overall = App.NextMatch();
                bool canPlay = overall != null && overall.IsEurope && overall.Fixture == next;
                string stage = App.Save.Europe.Knockout.Contains(next) ? EuropeEngine.StageLabel(next.Round) : "联赛阶段第 " + next.Round + " 轮";
                Theme.Text(g, stage + " · " + next.Date, Theme.F(7.8f), Theme.Dim, x + 20, y + 44);
                Theme.Shield(g, new Rectangle(x + 20, y + 68, 46, 46), home ? World.Team(App.Save.TeamId).PrimaryColor : opponent.PrimaryColor,
                    home ? World.Team(App.Save.TeamId).SecondaryColor : opponent.SecondaryColor, (home ? World.Team(App.Save.TeamId) : opponent).Short, false);
                Theme.Text(g, (home ? "主场 vs " : "客场 @ ") + opponent.Short, Theme.FB(12f), Theme.Ink, x + 78, y + 74);
                Theme.Text(g, home ? "主场" : "客场", Theme.F(7.6f), Theme.Muted, x + 78, y + 96);
                Rectangle play = new Rectangle(x + 20, y + 132, width - 40, 40);
                Theme.Button(g, play, canPlay ? "进入欧冠比赛" : "等待更早比赛", true, canPlay && Hover("europe-play"), canPlay);
                if (canPlay) AddHit("europe-play", play, delegate { App.ShowEuropeMatch(); });
                Rectangle quick = new Rectangle(x + 20, y + 178, width - 40, 28);
                Theme.Button(g, quick, "快速模拟本轮", false, canPlay && Hover("europe-quick"), canPlay);
                if (canPlay) AddHit("europe-quick", quick, delegate { App.QuickEuropeMatch(); });
            }

            Rectangle info = new Rectangle(x, y + 238, width, 180);
            Theme.Card(g, info, 14);
            Theme.Text(g, "联赛阶段规则", Theme.FB(9.6f), Theme.Ink, x + 20, y + 256);
            Theme.Text(g, "· 36 队，每队 8 场，前 8 名直接晋级。", Theme.F(7.8f), Theme.Muted, x + 20, y + 284);
            Theme.Text(g, "· 前 8 直通 16 强；第 9-24 名打附加赛。", Theme.F(7.8f), Theme.Muted, x + 20, y + 308);
            Theme.Text(g, "· 附加赛胜者与联赛前 8 会师 16 强。", Theme.F(7.8f), Theme.Muted, x + 20, y + 332);
            Theme.Text(g, "当前排名：" + (EuropeEngine.UserPosition(World, App.Save)) + " / 36",
                Theme.FB(8.6f), Theme.Gold, x + 20, y + 362);
            ContentHeight = Math.Max(ContentHeight, y + 440);
        }
    }
}
