using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class CupView : AppView
    {
        public override string Title { get { return "杯赛"; } }
        public override string NavKey { get { return "cup"; } }

        public CupView(MainForm app) : base(app) { }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int pad = 30;
            ContentHeight = Math.Max(Height, 920);
            Theme.Text(g, "DOMESTIC CUP · " + App.Save.Season + "/" + (App.Save.Season + 1), Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "国内杯赛", Theme.FB(23f), Theme.Ink, pad, 42);

            if (App.Save.Cup == null || !App.Save.Cup.Active)
            {
                Theme.Text(g, "本赛季没有杯赛。", Theme.F(10f), Theme.Muted, pad, 100);
                return;
            }

            CupState cup = App.Save.Cup;
            Theme.Text(g, cup.Name + " · 预选轮至 8 强平局重赛 · 半决赛/决赛点球决胜", Theme.F(9.0f), Theme.Muted, pad, 94);
            Fixture next = CupEngine.UserFixture(World, App.Save);
            RenderNext(g, pad, 128, W - pad * 2, next, cup);

            int y = 292;
            for (int stage = 1; stage <= 5; stage++)
            {
                List<Fixture> ties = cup.Fixtures.Where(f => f.Round == stage).ToList();
                if (ties.Count == 0) continue;
                List<Fixture> replays = cup.Replays.Where(f => f.Round == stage).ToList();
                int height = 54 + (ties.Count + replays.Count) * 34;
                Rectangle card = new Rectangle(pad, y, W - pad * 2, height);
                Theme.Card(g, card, 12);
                Theme.Text(g, CupEngine.StageNames[stage], Theme.FB(9.4f), Theme.Gold, pad + 18, y + 14);
                Theme.Right(g, stage == cup.Stage && !cup.Finished ? "进行中" : "已结束",
                    Theme.F(7.2f), stage == cup.Stage && !cup.Finished ? Theme.Green : Theme.Dim,
                    new Rectangle(pad + W - pad * 2 - 100, y + 14, 80, 18));
                int rowY = y + 42;
                foreach (Fixture tie in ties)
                {
                    RenderTie(g, pad, rowY, W, tie, stage, cup, false);
                    rowY += 34;
                }
                foreach (Fixture replay in replays)
                {
                    RenderTie(g, pad, rowY, W, replay, stage, cup, true);
                    rowY += 34;
                }
                y += height + 12;
            }

            if (!string.IsNullOrEmpty(cup.Champion))
            {
                Team champion = World.Team(cup.Champion);
                Theme.Text(g, "冠军：" + (champion != null ? champion.Name : cup.Champion), Theme.FB(14f), Theme.Gold, pad, y + 12);
            }
            ContentHeight = Math.Max(ContentHeight, y + 70);
        }

        private void RenderTie(Graphics g, int pad, int rowY, int W, Fixture tie, int stage, CupState cup, bool replay)
        {
            Team home = World.Team(tie.HomeId);
            Team away = World.Team(tie.AwayId);
            bool user = tie.Involves(App.Save.TeamId);
            if (user) Theme.FillRounded(g, new Rectangle(pad + 12, rowY - 2, W - pad * 2 - 24, 28), 6, Color.FromArgb(35, 50, 78));
            Theme.Text(g, replay ? "重赛 " + (home != null ? home.Short : "") : (home != null ? home.Short : ""),
                Theme.F(8.0f), replay ? Theme.Gold : user ? Theme.Ink : Theme.Muted, pad + 22, rowY + 3);
            string score = tie.Played ? tie.HomeGoals + " - " + tie.AwayGoals : "vs";
            if (tie.Played && tie.ExtraTimePlayed) score += " 加时 " + tie.HomeExtraGoals + "-" + tie.AwayExtraGoals;
            if (tie.Played && tie.HomePenalties > 0) score += " 点球 " + tie.HomePenalties + "-" + tie.AwayPenalties;
            Theme.Center(g, score, Theme.FB(8.6f), tie.Played ? Theme.Ink : Theme.Dim,
                new Rectangle(pad + W / 2 - 50, rowY, 100, 22));
            Theme.Text(g, away != null ? away.Short : "", Theme.F(8.0f), user ? Theme.Ink : Theme.Muted, pad + W / 2 + 80, rowY + 3);
            string right = "";
            Color rightColor = Theme.Green;
            if (!replay && tie.Played && CupEngine.NeedsReplay(tie))
            {
                right = "待重赛";
                rightColor = Theme.Gold;
            }
            else if (tie.Played && (cup.Finished || stage < cup.Stage))
            {
                Team winner = World.Team(CupEngine.TieWinner(World, App.Save, tie));
                right = "晋级 " + (winner != null ? winner.Short : "");
            }
            if (right.Length > 0)
                Theme.Right(g, right, Theme.F(7.2f), rightColor, new Rectangle(pad + W - 220, rowY, 180, 22));
        }

        private void RenderNext(Graphics g, int x, int y, int width, Fixture next, CupState cup)
        {
            Rectangle card = new Rectangle(x, y, width, 140);
            Theme.Card(g, card, 14);
            Theme.Text(g, "下一场杯赛", Theme.FB(10f), Theme.Ink, x + 20, y + 16);
            if (next == null)
            {
                Theme.Text(g, cup.Finished ? "杯赛已结束" : "没有待踢比赛", Theme.FB(12f), Theme.Gold, x + 20, y + 52);
                if (!string.IsNullOrEmpty(cup.Champion))
                    Theme.Text(g, "冠军：" + (World.Team(cup.Champion) != null ? World.Team(cup.Champion).Name : cup.Champion),
                        Theme.F(9f), Theme.Muted, x + 20, y + 82);
                return;
            }
            Team opponent = World.Team(next.HomeId == App.Save.TeamId ? next.AwayId : next.HomeId);
            UserMatchInfo overall = App.NextMatch();
            bool canPlay = overall != null && overall.IsCup && overall.Fixture == next;
            Theme.Text(g, CupEngine.StageNames[next.Round] + (next.Replay ? " · 重赛" : "") + " · " + next.Date +
                (string.IsNullOrEmpty(next.Note) ? "" : " · " + next.Note), Theme.F(7.8f), Theme.Dim, x + 20, y + 42);
            Theme.Text(g, (next.HomeId == App.Save.TeamId ? "主场 vs " : "客场 @ ") + opponent.Short, Theme.FB(12f), Theme.Ink, x + 20, y + 66);
            Rectangle play = new Rectangle(x + width - 300, y + 52, 130, 40);
            Theme.Button(g, play, canPlay ? "进入杯赛" : "等待更早比赛", true, canPlay && Hover("cup-play"), canPlay);
            if (canPlay) AddHit("cup-play", play, delegate { App.ShowCupMatch(); });
            Rectangle quick = new Rectangle(x + width - 160, y + 52, 130, 40);
            Theme.Button(g, quick, "快速模拟", false, canPlay && Hover("cup-quick"), canPlay);
            if (canPlay) AddHit("cup-quick", quick, delegate { App.QuickCupMatch(); });
        }
    }
}
