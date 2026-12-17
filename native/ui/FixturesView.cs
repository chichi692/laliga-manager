using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class FixturesView : AppView
    {
        private int selectedRound;

        public override string Title { get { return "赛程"; } }
        public override string NavKey { get { return "fixtures"; } }

        public FixturesView(MainForm app) : base(app)
        {
            Fixture next = Career.NextUserFixture(app.Save);
            selectedRound = next != null ? next.Round : Math.Max(1, app.Save.CurrentRound);
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 30;
            ContentHeight = Math.Max(H, 820);
            League league = World.LeagueById[App.Save.LeagueId];
            Theme.Text(g, "FIXTURES · " + league.Short + " · " + App.Save.Season + "/" + (App.Save.Season + 1), Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "赛程", Theme.FB(23f), Theme.Ink, pad, 42);
            Theme.Text(g, Career.RoundLabel(App.Save) + " · " + ClubEngine.WindowLabel(App.Save) +
                " · 冬歇期 12 月下旬至 1 月初 · 夏休 6-7 月", Theme.F(9.0f), Theme.Muted, pad, 94);

            int leftWidth = 300;
            RenderRounds(g, pad, 116, leftWidth, 600);
            RenderRoundDetail(g, pad + leftWidth + 18, 116, W - pad * 2 - leftWidth - 18, 600);
            RenderNext(g, pad, 738, W - pad * 2, 54);
        }

        private void RenderRounds(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            Theme.Text(g, "轮次", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "金框为当前轮次", Theme.F(7.4f), Theme.Dim, x + 20, y + 44);

            int total = Career.TotalRounds(App.Save);
            int columns = 5;
            int cell = 44;
            int gap = 8;
            int startX = x + 20;
            int startY = y + 64;
            for (int i = 1; i <= total; i++)
            {
                int col = (i - 1) % columns;
                int row = (i - 1) / columns;
                Rectangle chip = new Rectangle(startX + col * (cell + gap), startY + row * (36 + gap), cell, 36);
                bool current = i == selectedRound;
                bool played = App.Save.Fixtures.Where(f => f.Round == i).All(f => f.Played);
                Color fill = current ? Theme.Gold : played ? Color.FromArgb(22, 40, 54) : Theme.Panel2;
                Color text = current ? Color.FromArgb(20, 24, 32) : played ? Theme.Muted : Theme.Ink;
                Theme.FillRounded(g, chip, 8, fill);
                if (!current) Theme.StrokeRounded(g, chip, 8, Theme.LineSoft, 1);
                Theme.Center(g, i.ToString(), Theme.FB(8.8f), text, chip);
                if (played && !current)
                    Theme.FillRounded(g, new Rectangle(chip.Right - 7, chip.Y + 4, 3, 3), 2, Theme.Green);

                int captured = i;
                AddHit("round-" + i, chip, delegate { selectedRound = captured; ResetScroll(); });
            }

            int rows = (total + columns - 1) / columns;
            int listBottom = startY + rows * 44;
            Theme.Text(g, "已完成 " + App.Save.Fixtures.Where(f => f.Played).Select(f => f.Round).Distinct().Count() + " / " + total + " 轮",
                Theme.F(7.8f), Theme.Dim, x + 20, Math.Min(y + height - 30, listBottom + 12));
        }

        private void RenderRoundDetail(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 14);
            List<Fixture> fixtures = App.Save.Fixtures.Where(f => f.Round == selectedRound).OrderBy(f => f.HomeId).ToList();
            int total = Career.TotalRounds(App.Save);
            string date = selectedRound <= App.Save.RoundDates.Count ? TextUtil.DateLong(Career.RoundDate(App.Save, selectedRound)) : "";
            string note = Career.RoundNote(App.Save, selectedRound);
            Theme.Text(g, "第 " + selectedRound + " 轮", Theme.FB(16f), Theme.Ink, x + 22, y + 18);
            Theme.Text(g, date + " · " + (selectedRound <= App.Save.CurrentRound ? "已结束" : selectedRound == App.Save.CurrentRound + 1 ? "下一轮" : "未开始") +
                (note.Length > 0 ? " · " + note : ""),
                Theme.F(8.2f), note.Length > 0 ? Theme.Gold : Theme.Muted, x + 22, y + 54);

            int rowY = y + 92;
            foreach (Fixture fixture in fixtures)
            {
                Team home = World.Team(fixture.HomeId);
                Team away = World.Team(fixture.AwayId);
                bool user = fixture.Involves(App.Save.TeamId);
                Rectangle row = new Rectangle(x + 14, rowY, width - 28, 44);
                if (user) Theme.FillRounded(g, row, 9, Color.FromArgb(34, 50, 78));

                Theme.Shield(g, new Rectangle(x + 24, rowY + 8, 24, 24), home.PrimaryColor, home.SecondaryColor, home.Short, false);
                Theme.Shield(g, new Rectangle(x + width - 48, rowY + 8, 24, 24), away.PrimaryColor, away.SecondaryColor, away.Short, false);
                Theme.Text(g, TextUtil.Short(home.Short, 8), user ? Theme.FB(9.0f) : Theme.F(9.0f), user ? Theme.Ink : Theme.Muted, x + 56, rowY + 5);
                Theme.Right(g, TextUtil.Short(away.Short, 8), user ? Theme.FB(9.0f) : Theme.F(9.0f), user ? Theme.Ink : Theme.Muted,
                    new Rectangle(x + width - 220, rowY + 5, 164, 22));

                string center = fixture.Played ? fixture.HomeGoals + " - " + fixture.AwayGoals : fixture.Postponed ? "延期" : "VS";
                Theme.Center(g, center, Theme.FB(10.0f), fixture.Played ? Theme.Gold : fixture.Postponed ? Theme.Red : Theme.Dim,
                    new Rectangle(x + width / 2 - 40, rowY + 2, 80, 24));

                string day = Career.FixtureDate(App.Save, fixture).ToString("MM月dd日") + " · " +
                    SeasonCalendar.WeekdayLabel(Career.FixtureDate(App.Save, fixture));
                string noteText = string.IsNullOrEmpty(fixture.Note) ? "" : " · " + fixture.Note;
                Theme.Text(g, day + noteText, Theme.F(7.0f),
                    string.IsNullOrEmpty(fixture.Note) ? Theme.Dim : Theme.Gold,
                    x + 56, rowY + 26);
                rowY += 44;
            }

            if (fixtures.Count == 0)
                Theme.Text(g, "本轮暂无比赛", Theme.F(9.0f), Theme.Dim, x + 22, y + 100);

            Fixture userFixture = fixtures.FirstOrDefault(f => f.Involves(App.Save.TeamId));
            UserMatchInfo nextMatch = App.NextMatch();
            if (userFixture != null && !userFixture.Played && nextMatch != null && nextMatch.IsLeague &&
                nextMatch.Fixture == userFixture)
            {
                Rectangle button = new Rectangle(x + width - 180, y + height - 58, 158, 40);
                Theme.Button(g, button, "进入比赛", true, Hover("play-round"), true);
                AddHit("play-round", button, delegate { App.ShowMatch(); });
            }
        }

        private void RenderNext(Graphics g, int x, int y, int width, int height)
        {
            UserMatchInfo info = App.NextMatch();
            if (info == null) return;
            Fixture next = info.Fixture;
            Team opponent = World.Team(next.HomeId == App.Save.TeamId ? next.AwayId : next.HomeId);
            bool home = next.HomeId == App.Save.TeamId;
            Theme.Text(g, "下一场正式比赛：" + info.Competition + " · " + info.Stage + " · " +
                (home ? "主场 vs " : "客场 @ ") + opponent.Name + " · " +
                TextUtil.DateLong(Career.FixtureDate(App.Save, next)) +
                (string.IsNullOrEmpty(next.Note) ? "" : " · " + next.Note),
                Theme.F(8.6f), Theme.Muted, x, y);
            Rectangle button = new Rectangle(x + width - 150, y - 8, 150, 38);
            Theme.Button(g, button, "快速模拟", false, Hover("quick-next"), true);
            AddHit("quick-next", button, delegate { App.QuickPlayNextMatch(); });
        }
    }
}
