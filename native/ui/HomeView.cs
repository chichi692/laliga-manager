using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    public class HomeView : AppView
    {
        public override string Title { get { return "教练席"; } }
        public override string NavKey { get { return "home"; } }

        public HomeView(MainForm app) : base(app) { }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 30;
            ContentHeight = Math.Max(H, 850);
            Team team = World.Team(App.Save.TeamId);
            League league = World.LeagueById[App.Save.LeagueId];

            Theme.Text(g, "COACH OFFICE · " + league.Short + " · " + App.Save.Season + "/" + (App.Save.Season + 1), Theme.FB(8.2f), Theme.Gold, pad, 18);
            Theme.Text(g, "欢迎回来，" + TextUtil.Short(team.Name, 10) + " 主帅", Theme.FB(23f), Theme.Ink, pad, 42);
            string subtitle;
            if (App.Save.Phase == "finished")
                subtitle = "赛季已经结束，董事会正在等待你的总结。";
            else
            {
                UserMatchInfo next = App.NextMatch();
                subtitle = next == null ? "赛季进入尾声。" :
                    next.Competition + " · " + next.Stage + " · " +
                    TextUtil.DateLong(Career.FixtureDate(App.Save, next.Fixture)) + " · 对手 " +
                    World.Team(next.Fixture.HomeId == team.Id ? next.Fixture.AwayId : next.Fixture.HomeId).Name;
            }
            Theme.Text(g, subtitle, Theme.F(9.2f), Theme.Muted, pad, 108);

            if (App.Save.Phase == "finished")
            {
                RenderSeasonReview(g, W, H, team);
                return;
            }

            int rightWidth = 318;
            int mainWidth = W - pad * 2 - rightWidth - 18;
            RenderNextMatch(g, pad, 136, mainWidth, 242, team);
            RenderBoard(g, W - rightWidth - pad, 136, rightWidth, 242, team);
            RenderStats(g, pad, 396, W - pad * 2, 104, team);
            RenderMiniTable(g, pad, 520, mainWidth, 312, team);
            RenderNews(g, W - rightWidth - pad, 520, rightWidth, 312);
        }

        private void RenderNextMatch(Graphics g, int x, int y, int width, int height, Team team)
        {
            UserMatchInfo next = App.NextMatch();
            Fixture fixture = next != null ? next.Fixture : null;
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 15);

            if (next == null)
            {
                Theme.Text(g, "赛季结束", Theme.FB(16f), Theme.Ink, x + 24, y + 28);
                Theme.Text(g, "所有比赛都已经完成。", Theme.F(9f), Theme.Muted, x + 24, y + 58);
                return;
            }

            bool home = fixture.HomeId == team.Id;
            Team opponent = World.Team(home ? fixture.AwayId : fixture.HomeId);
            using (SolidBrush accent = new SolidBrush(team.PrimaryColor))
                g.FillRectangle(accent, card.X, card.Y + 18, 4, card.Height - 36);

            Theme.Text(g, "NEXT MATCH · " + next.Competition + " · " + next.Stage,
                Theme.FB(8.2f), fixture.Postponed ? Theme.Red : Theme.Gold, x + 24, y + 20);
            Theme.Text(g, fixture.Postponed ? "球迷事件后延期" : home ? "主场作战" : "客场挑战",
                Theme.F(8.6f), fixture.Postponed ? Theme.Red : Theme.Muted, x + 24, y + 40);
            if (next.IsLeague)
            {
                bool scouted = App.Save.ScoutMissionRound == fixture.Round;
                Rectangle scout = new Rectangle(x + width - 142, y + 18, 118, 30);
                Theme.Button(g, scout, scouted ? "分析组已派出" : "派分析组", false, Hover("scout-send"), !scouted && App.Save.Budget >= 2);
                AddHit("scout-send", scout, delegate { if (!scouted) App.SendScout(); });
            }

            int centerX = x + width / 2;
            Rectangle homeShield = new Rectangle(centerX - 226, y + 68, 62, 62);
            Rectangle awayShield = new Rectangle(centerX + 164, y + 68, 62, 62);
            Theme.Shield(g, homeShield, team.PrimaryColor, team.SecondaryColor, team.Short, true);
            Theme.Shield(g, awayShield, opponent.PrimaryColor, opponent.SecondaryColor, opponent.Short, true);

            Theme.Center(g, TextUtil.Short(team.Short, 8), Theme.FB(12.5f), Theme.Ink,
                new Rectangle(centerX - 290, y + 136, 190, 26));
            Theme.Center(g, TextUtil.Short(opponent.Short, 8), Theme.FB(12.5f), Theme.Ink,
                new Rectangle(centerX + 100, y + 136, 190, 26));

            Theme.Center(g, "VS", Theme.FB(17f), Theme.Dim, new Rectangle(centerX - 44, y + 78, 88, 40));
            string date = TextUtil.DateLong(Career.FixtureDate(App.Save, fixture));
            Theme.Center(g, date + (string.IsNullOrEmpty(fixture.Note) ? "" : " · " + fixture.Note), Theme.F(8.4f),
                string.IsNullOrEmpty(fixture.Note) ? Theme.Muted : Theme.Gold, new Rectangle(centerX - 190, y + 116, 380, 24));
            Theme.Center(g, "20:00 · " + Career.WeatherFor(fixture.Round, fixture.HomeId) + " · 裁判 " + Career.RefereeFor(fixture.Round, fixture.HomeId),
                Theme.F(7.8f), Theme.Dim, new Rectangle(centerX - 160, y + 178, 320, 22));

            Rectangle play = new Rectangle(x + 24, y + height - 62, 150, 42);
            Theme.Button(g, play, next.IsCup ? "进入杯赛" : next.IsEurope ? "进入欧冠" : "进入比赛", true, Hover("play"), true);
            AddHit("play", play, delegate { App.ShowMatch(); });

            Rectangle quick = new Rectangle(x + 184, y + height - 62, 120, 42);
            Theme.Button(g, quick, "快速模拟", false, Hover("quick"), true);
            AddHit("quick", quick, delegate { App.QuickPlayNextMatch(); });

            List<InternationalCallup> duty = InternationalEngine.Duty(App.Save);
            if (duty.Count > 0)
            {
                string names = string.Join("、", duty.Select(c => c.PlayerName).Take(2).ToArray());
                if (duty.Count > 2) names += " 等 " + duty.Count + " 人";
                Rectangle info = new Rectangle(x + 320, y + height - 38, width - 344, 18);
                Theme.Text(g, "国家队：" + TextUtil.Short(names, 24) + " 归队，体能下滑",
                    Theme.F(7.6f), Theme.Gold, info.X, info.Y);
            }
            else if (App.Save.Lineup.Count < 11)
            {
                Rectangle warn = new Rectangle(x + 320, y + height - 50, width - 344, 20);
                Theme.Text(g, "首发未满 11 人，建议先去球队页排阵", Theme.F(8f), Theme.Red, warn.X, warn.Y);
            }
        }

        private void RenderBoard(Graphics g, int x, int y, int width, int height, Team team)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 15);
            Theme.Text(g, "董事会", Theme.FB(8.0f), Theme.Gold, x + 20, y + 18);
            Theme.Text(g, App.Save.Objective, Theme.FB(14f), Theme.Ink, x + 20, y + 38);
            Theme.Text(g, "当前排名第 " + Career.UserPosition(World, App.Save) + " · 目标 " + App.Save.ObjectiveRank + " 名以内",
                Theme.F(8.0f), Theme.Muted, x + 20, y + 94);

            int barY = y + 124;
            Theme.Text(g, "董事会信心", Theme.F(8.0f), Theme.Muted, x + 20, barY);
            Theme.Right(g, App.Save.Confidence + "%", Theme.FB(8.2f), App.Save.Confidence >= 55 ? Theme.Green : App.Save.Confidence >= 35 ? Theme.Gold : Theme.Red,
                new Rectangle(x + 20, barY, width - 40, 18));
            Theme.Bar(g, new Rectangle(x + 20, barY + 21, width - 40, 6), App.Save.Confidence, 100,
                App.Save.Confidence >= 55 ? Theme.Green : App.Save.Confidence >= 35 ? Theme.Gold : Theme.Red);

            int rowY = barY + 42;
            Theme.Text(g, "预算", Theme.F(8.0f), Theme.Muted, x + 20, rowY);
            Theme.Text(g, TextUtil.Money(App.Save.Budget), Theme.FB(9.0f), Theme.Ink, x + 66, rowY - 1);
            Theme.Text(g, "球迷", Theme.F(8.0f), Theme.Muted, x + width - 132, rowY);
            Theme.Text(g, App.Save.FanSupport + "", Theme.FB(9.0f), Theme.Ink, x + width - 92, rowY - 1);

            Theme.Divider(g, x + 20, y + height - 62, x + width - 20);
            Theme.Text(g, BoardLine(App.Save.Confidence), Theme.F(7.8f), Theme.Dim, x + 20, y + height - 48);
        }

        private string BoardLine(int confidence)
        {
            if (confidence >= 75) return "主席：更衣室气氛很好，继续这样踢。";
            if (confidence >= 55) return "主席：目前令人满意，但还不到放松的时候。";
            if (confidence >= 35) return "主席：成绩低于预期，你需要一波连胜。";
            return "主席：如果下一场再输，董事会会重新考虑你的位置。";
        }

        private void RenderStats(Graphics g, int x, int y, int width, int height, Team team)
        {
            List<TableRow> table = Engine.BuildTable(World, App.Save);
            TableRow row = table.FirstOrDefault(r => r.TeamId == team.Id);
            int position = table.FindIndex(r => r.TeamId == team.Id) + 1;
            int gap = 14;
            int cardWidth = (width - gap * 2) / 3;
            string[] labels = { "联赛排名", "赛季战绩", "进 / 失球" };
            string[] values = {
                position + " / " + table.Count,
                row == null ? "0 场" : row.Won + "胜 " + row.Drawn + "平 " + row.Lost + "负",
                row == null ? "0 / 0" : row.GoalsFor + " / " + row.GoalsAgainst
            };
            string[] hints = {
                "目标 " + App.Save.ObjectiveRank + " 名以内",
                "场均 " + (row == null || row.Played == 0 ? "0.0" : ((double)row.Points / row.Played).ToString("0.00")) + " 分",
                "净胜球 " + (row == null ? "0" : (row.GoalsFor - row.GoalsAgainst).ToString())
            };
            for (int i = 0; i < 3; i++)
            {
                Rectangle card = new Rectangle(x + i * (cardWidth + gap), y, cardWidth, height);
                Theme.Card(g, card, 12);
                Theme.Text(g, labels[i], Theme.F(8.0f), Theme.Muted, card.X + 18, card.Y + 16);
                Theme.Text(g, values[i], Theme.FB(17f), i == 0 ? Theme.Gold : Theme.Ink, card.X + 18, card.Y + 38);
                Theme.Text(g, hints[i], Theme.F(7.8f), Theme.Dim, card.X + 18, card.Y + 72);
            }
        }

        private void RenderMiniTable(Graphics g, int x, int y, int width, int height, Team team)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 15);
            Theme.Text(g, "联赛积分榜", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            Theme.Text(g, "前四欧冠 · 5-6 欧联 · 末三降级", Theme.F(7.4f), Theme.Dim, x + 20, y + 50);

            List<TableRow> table = Engine.BuildTable(World, App.Save);
            int userIndex = table.FindIndex(r => r.TeamId == team.Id);
            int start = Math.Max(0, Math.Min(table.Count - 7, userIndex - 3));
            int rowY = y + 74;
            int rowHeight = 28;
            Theme.Text(g, "#", Theme.F(7.2f), Theme.Dim, x + 20, rowY);
            Theme.Text(g, "球队", Theme.F(7.2f), Theme.Dim, x + 50, rowY);
            Theme.Text(g, "场", Theme.F(7.2f), Theme.Dim, x + width - 134, rowY);
            Theme.Text(g, "净", Theme.F(7.2f), Theme.Dim, x + width - 96, rowY);
            Theme.Text(g, "分", Theme.F(7.2f), Theme.Dim, x + width - 56, rowY);
            Theme.Divider(g, x + 20, rowY + 20, x + width - 20);
            rowY += 28;

            for (int i = start; i < Math.Min(table.Count, start + 7); i++)
            {
                TableRow row = table[i];
                bool isUser = row.TeamId == team.Id;
                if (isUser)
                    Theme.FillRounded(g, new Rectangle(x + 14, rowY - 4, width - 28, 28), 6, Color.FromArgb(38, 55, 84));
                Color accent = i < 4 ? Theme.Blue : i < 6 ? Theme.Green : i >= table.Count - 3 ? Theme.Red : Theme.Line;
                Theme.FillRounded(g, new Rectangle(x + 20, rowY + 4, 3, 14), 1, accent);
                Theme.Text(g, (i + 1).ToString(), Theme.F(8.2f), isUser ? Theme.Gold : Theme.Muted, x + 28, rowY + 2);
                Team rowTeam = World.Team(row.TeamId);
                Theme.Shield(g, new Rectangle(x + 50, rowY + 2, 20, 20), rowTeam.PrimaryColor, rowTeam.SecondaryColor, rowTeam.Short, false);
                Theme.Text(g, TextUtil.Short(rowTeam.Short, 7), isUser ? Theme.FB(8.8f) : Theme.F(8.8f), isUser ? Theme.Ink : Theme.Muted, x + 76, rowY + 2);
                Theme.Center(g, row.Played.ToString(), Theme.F(8.0f), Theme.Muted, new Rectangle(x + width - 142, rowY, 30, 24));
                Theme.Center(g, row.GoalDifference.ToString("+0;-0;0"), Theme.F(8.0f), Theme.Muted, new Rectangle(x + width - 106, rowY, 34, 24));
                Theme.Center(g, row.Points.ToString(), Theme.FB(9.2f), isUser ? Theme.Gold : Theme.Ink, new Rectangle(x + width - 64, rowY, 38, 24));
                rowY += rowHeight;
            }
        }

        private void RenderNews(Graphics g, int x, int y, int width, int height)
        {
            Rectangle card = new Rectangle(x, y, width, height);
            Theme.Card(g, card, 15);
            Theme.Text(g, "俱乐部动态", Theme.FB(10.5f), Theme.Ink, x + 20, y + 18);
            int unread = App.Save.UnreadEvents;
            Theme.Text(g, "每日动态" + (unread > 0 ? " · 新 " + unread + " 条" : ""),
                Theme.F(7.4f), unread > 0 ? Theme.Gold : Theme.Dim, x + 20, y + 44);
            Rectangle all = new Rectangle(x + width - 128, y + 12, 108, 28);
            Theme.Button(g, all, "查看全部", false, Hover("home-events"), true);
            AddHit("home-events", all, delegate { App.ShowOffice("events"); });

            int rowY = y + 72;
            int shown = 0;
            if (App.Save.DayEvents != null)
            {
                foreach (DayEvent ev in App.Save.DayEvents)
                {
                    if (shown >= 5) break;
                    string dateText = "";
                    DateTime day;
                    if (DateTime.TryParse(ev.Date, out day)) dateText = day.Month + "/" + day.Day + " ";
                    Theme.FillRounded(g, new Rectangle(x + 20, rowY + 7, 5, 5), 3,
                        ev.Severity >= 3 ? Theme.Red : ev.Severity == 2 ? Theme.Gold : Theme.Dim);
                    Theme.Text(g, TextUtil.Short(dateText + ev.Title, 28), Theme.F(8.0f),
                        shown == 0 ? Theme.Ink : Theme.Muted, x + 34, rowY);
                    rowY += 30;
                    shown++;
                }
            }
            if (shown == 0)
            {
                for (int i = 0; i < Math.Min(5, App.Save.News.Count); i++)
                {
                    string news = App.Save.News[i];
                    Theme.FillRounded(g, new Rectangle(x + 20, rowY + 7, 5, 5), 3, i == 0 ? Theme.Gold : Theme.Dim);
                    Theme.Text(g, TextUtil.Short(news, 28), Theme.F(8.0f), i == 0 ? Theme.Ink : Theme.Muted, x + 34, rowY);
                    rowY += 30;
                }
            }

            Theme.Divider(g, x + 20, y + height - 54, x + width - 20);
            Theme.Text(g, "下一场", Theme.F(7.4f), Theme.Dim, x + 20, y + height - 40);
            UserMatchInfo next = App.NextMatch();
            if (next != null)
            {
                Team opponent = World.Team(next.Fixture.HomeId == App.Save.TeamId ? next.Fixture.AwayId : next.Fixture.HomeId);
                Theme.Text(g, TextUtil.Short(next.Competition + " · " +
                    (next.Fixture.HomeId == App.Save.TeamId ? "主场 vs " : "客场 @ ") + opponent.Short, 24),
                    Theme.FB(8.4f), Theme.Ink, x + 70, y + height - 41);
            }
        }

        private void RenderSeasonReview(Graphics g, int W, int H, Team team)
        {
            int pad = 30;
            List<TableRow> table = Engine.BuildTable(World, App.Save);
            int position = table.FindIndex(r => r.TeamId == team.Id) + 1;
            TableRow row = table.FirstOrDefault(r => r.TeamId == team.Id);
            string grade = Career.SeasonGrade(World, App.Save);

            Rectangle hero = new Rectangle(pad, 136, W - pad * 2, 270);
            Theme.Card(g, hero, 15);
            Theme.Text(g, "SEASON REVIEW · " + App.Save.Season + "/" + (App.Save.Season + 1), Theme.FB(8.2f), Theme.Gold, hero.X + 28, hero.Y + 24);
            Theme.Text(g, "赛季结束", Theme.FB(27f), Theme.Ink, hero.X + 28, hero.Y + 44);
            Theme.Text(g, "最终排名 第 " + position + " 名 · " + grade, Theme.FB(12f),
                grade == "未达标" ? Theme.Red : grade == "达标" ? Theme.Green : Theme.Gold, hero.X + 28, hero.Y + 106);
            Theme.Text(g, "战绩 " + row.Won + "胜 " + row.Drawn + "平 " + row.Lost + "负 · 进 " + row.GoalsFor + " 球 / 失 " + row.GoalsAgainst + " 球 · " + row.Points + " 分",
                Theme.F(9.0f), Theme.Muted, hero.X + 28, hero.Y + 138);

            bool fullyComplete = Career.SeasonFullyComplete(App.Save);
            Rectangle next = new Rectangle(hero.X + 28, hero.Y + 182, 180, 44);
            if (fullyComplete)
            {
                Theme.Button(g, next, "开启新赛季", true, Hover("next-season"), true);
                AddHit("next-season", next, delegate { App.StartNextSeason(); });
            }
            else
            {
                string pending = "";
                if (App.Save.Cup != null && App.Save.Cup.Active && !App.Save.Cup.Finished)
                    pending += "国内杯赛";
                if (App.Save.Europe != null && App.Save.Europe.Active && !App.Save.Europe.Finished)
                    pending += (pending.Length > 0 ? "、" : "") + "欧冠";
                Theme.Text(g, "还有" + pending + "未完成，不能开启新赛季。", Theme.F(8.2f), Theme.Gold, hero.X + 28, hero.Y + 160);
                Theme.Button(g, next, "模拟剩余赛事", true, Hover("finish-competitions"), true);
                AddHit("finish-competitions", next, delegate { App.SimulateRemainingCompetitions(); });
            }
            Rectangle tableButton = new Rectangle(hero.X + 222, hero.Y + 182, 130, 44);
            Theme.Button(g, tableButton, "查看积分榜", false, Hover("table"), true);
            AddHit("table", tableButton, delegate { App.ShowTable(); });

            Theme.Text(g, "董事会评语", Theme.FB(8.6f), Theme.Gold, hero.X + 400, hero.Y + 42);
            Theme.Text(g, SeasonComment(grade), Theme.F(9.2f), Theme.Ink, hero.X + 400, hero.Y + 68);

            Rectangle summary = new Rectangle(pad, 428, W - pad * 2, 250);
            Theme.Card(g, summary, 15);
            Theme.Text(g, "本赛季回顾", Theme.FB(10.5f), Theme.Ink, summary.X + 22, summary.Y + 20);
            int y = summary.Y + 56;
            foreach (ResultRecord result in App.Save.FormResults.Take(6))
            {
                Team opponent = World.Team(result.OpponentId);
                string score = result.GoalsFor + " - " + result.GoalsAgainst;
                string outcome = ClubEngine.OutcomeOf(result);
                Color color = outcome == "W" ? Theme.Green : outcome == "D" ? Theme.Gold : Theme.Red;
                string label = result.Competition == "联赛" ? "第 " + result.Round + " 轮" :
                    result.Competition + (string.IsNullOrEmpty(result.Stage) ? "" : " · " + result.Stage);
                Theme.Text(g, TextUtil.Short(label, 18), Theme.F(8.0f), Theme.Dim, summary.X + 22, y);
                Theme.Text(g, (result.Home ? "主场 vs " : "客场 @ ") + opponent.Short, Theme.F(8.8f), Theme.Muted, summary.X + 180, y);
                Theme.Text(g, score, Theme.FB(9.2f), color, summary.X + 410, y);
                y += 30;
            }
        }

        private string SeasonComment(string grade)
        {
            if (grade == "超预期") return "你把球队带到了没人预料到的高度。\n董事会已经准备好下赛季的预算。";
            if (grade == "达标") return "目标完成。董事会认可你的工作，\n但下赛季的期望会更高。";
            if (grade == "勉强及格") return "结果不算漂亮，但至少没有失控。\n你需要在新赛季证明自己。";
            return "董事会非常失望。\n如果下赛季开局再这样，你会被解雇。";
        }
    }
}
