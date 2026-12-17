using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FiveLeagues
{
    /// <summary>董事会解雇主帅后的结局页：只能重新选择球队或退出，不能继续原生涯。</summary>
    public class FiredView : AppView
    {
        public override string Title { get { return "教练席"; } }
        public override string Subtitle { get { return "合同已终止"; } }
        public override string NavKey { get { return "start"; } }

        public FiredView(MainForm app) : base(app) { }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int H = Height;
            int pad = 36;
            int width = Math.Min(980, W - pad * 2);
            int x = (W - width) / 2;
            ContentHeight = Math.Max(H, 760);

            Theme.Text(g, "CONTRACT TERMINATED · 董事会决定", Theme.FB(8.2f), Theme.Red, x, 28);
            Theme.Text(g, "你被董事会解雇了", Theme.FB(28f), Theme.Ink, x, 58);
            Theme.Text(g, "这段执教生涯已经结束。你可以整理完最后一次发布会，然后寻找新的工作。",
                Theme.F(9.6f), Theme.Muted, x, 116);

            Rectangle card = new Rectangle(x, 158, width, 388);
            Theme.Card(g, card, 16);
            SaveGame save = App.Save;
            Team team = save != null ? World.Team(save.TeamId) : null;
            if (save != null && team != null)
            {
                Theme.Shield(g, new Rectangle(x + 28, 186, 72, 72), team.PrimaryColor, team.SecondaryColor, team.Short, true);
                Theme.Text(g, team.Name, Theme.FB(18f), Theme.Ink, x + 120, 184);
                Theme.Text(g, save.Season + "/" + (save.Season + 1) + " 赛季 · 第 " + (save.CurrentRound + 1) + " 轮",
                    Theme.F(8.6f), Theme.Muted, x + 120, 220);
                Theme.Text(g, "合同终止 · " + save.SackedDate, Theme.F(8.6f), Theme.Red, x + 120, 244);

                Theme.Divider(g, x + 28, 286, x + width - 28);
                Theme.Text(g, "董事会信心", Theme.F(8.2f), Theme.Muted, x + 28, 306);
                Theme.Text(g, save.Confidence + "%", Theme.FB(15f), save.Confidence >= 55 ? Theme.Green : Theme.Red, x + 132, 302);
                Theme.Text(g, "解约原因", Theme.F(8.2f), Theme.Muted, x + 28, 344);
                Theme.Text(g, string.IsNullOrEmpty(save.SackedReason) ? "董事会认为球队需要新的方向。" : save.SackedReason,
                    Theme.F(9.0f), Theme.Ink, x + 132, 342);
                Theme.Text(g, "董事会声明", Theme.F(8.2f), Theme.Muted, x + 28, 382);
                Theme.Text(g, "“感谢你为俱乐部付出的工作。董事会认为，为了球队的下一步，需要更换主教练。”",
                    Theme.F(9.0f), Theme.Ink, x + 132, 380);

                Theme.Text(g, "最后几场正式比赛", Theme.FB(8.6f), Theme.Gold, x + 28, 424);
                int y = 450;
                foreach (ResultRecord result in (save.FormResults ?? new List<ResultRecord>()).Take(4))
                {
                    Team opponent = World.Team(result.OpponentId);
                    string label = result.Competition == "联赛" ? "第 " + result.Round + " 轮" :
                        result.Competition + (string.IsNullOrEmpty(result.Stage) ? "" : " · " + result.Stage);
                    string outcome = ClubEngine.OutcomeOf(result);
                    Color color = outcome == "W" ? Theme.Green : outcome == "D" ? Theme.Gold : Theme.Red;
                    Theme.Text(g, TextUtil.Short(label, 20), Theme.F(8.0f), Theme.Dim, x + 28, y);
                    Theme.Text(g, (result.Home ? "主场 vs " : "客场 @ ") + (opponent != null ? opponent.Short : result.OpponentId),
                        Theme.F(8.8f), Theme.Muted, x + 220, y);
                    Theme.Text(g, result.GoalsFor + " - " + result.GoalsAgainst, Theme.FB(9.2f), color, x + 476, y);
                    y += 25;
                }
                if ((save.FormResults == null || save.FormResults.Count == 0))
                    Theme.Text(g, "还没有正式比赛记录。", Theme.F(8.8f), Theme.Dim, x + 28, 456);
            }
            else
            {
                Theme.Text(g, "这段生涯已经结束。", Theme.F(13f), Theme.Ink, x + 28, 190);
            }

            Rectangle restart = new Rectangle(x, 590, 220, 48);
            Theme.Button(g, restart, "寻找新工作", true, Hover("fired-restart"), true);
            AddHit("fired-restart", restart, delegate { App.ShowStart(); }, true);

            Rectangle exit = new Rectangle(x + 238, 590, 150, 48);
            Theme.Button(g, exit, "退出游戏", false, Hover("fired-exit"), true);
            AddHit("fired-exit", exit, delegate { App.Close(); }, true);

            Theme.Text(g, "原存档会保留到你在选队页正式开始新生涯；被解雇的生涯不能继续。",
                Theme.F(7.8f), Theme.Dim, x, 660);
        }
    }
}
