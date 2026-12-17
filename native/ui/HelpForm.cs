using System;
using System.Drawing;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class HelpForm : Form
    {
        public HelpForm()
        {
            Text = "五大联赛经理 · 帮助";
            ClientSize = new Size(720, 590);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Bg;
            ForeColor = Theme.Ink;
            DoubleBuffered = true;
            KeyPreview = true;
            Paint += Render;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.X > ClientSize.Width - 120 && e.Y > ClientSize.Height - 62) Close();
            };
        }

        private void Render(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Theme.Bg))
                g.FillRectangle(bg, ClientRectangle);
            Theme.Text(g, "FIVE LEAGUES · HELP", Theme.FB(8f), Theme.Gold, 28, 20);
            Theme.Text(g, "快速上手", Theme.FB(24f), Theme.Ink, 28, 42);
            Theme.Text(g, "先看这 6 件事，剩下的在界面里慢慢摸。", Theme.F(9.5f), Theme.Muted, 28, 82);

            string[][] sections = {
                new string[] { "1. 先确认首发", "球队 → 首发与阵型。点击球场上的球员换人，赛前还可以在比赛中心直接调整。" },
                new string[] { "2. 管好体能", "球队 → 训练计划。一周双赛用恢复优先，阵容健康时用高强度换成长。" },
                new string[] { "3. 转会要双方同意", "报价后卖方可能还价；出售时买方会报价。租借费、工资承担、买断都可以谈。" },
                new string[] { "4. 看分析师报告", "主页面派分析组，赛前在比赛中心打开报告。采纳可能加成，也可能是烟雾弹。" },
                new string[] { "5. 关注更衣室", "连续缺阵会不满、申请离队。办公室 → 球员对话可以安抚或承诺首发。" },
                new string[] { "6. 财政和新闻", "办公室 → 财政看收支。左侧新闻是 AI 新闻室：全联赛战报、评论员专栏和球迷评论，可按栏目筛选。" }
            };
            int y = 122;
            foreach (string[] section in sections)
            {
                Rectangle card = new Rectangle(28, y, ClientSize.Width - 56, 58);
                Theme.FillRounded(g, card, 9, Theme.Panel2);
                Theme.Text(g, section[0], Theme.FB(9.4f), Theme.Gold, card.X + 16, card.Y + 8);
                Theme.Text(g, TextUtil.Short(section[1], 70), Theme.F(8.0f), Theme.Muted, card.X + 16, card.Y + 30);
                y += 66;
            }

            Theme.Text(g, "Esc / 关闭按钮退出", Theme.F(7.8f), Theme.Dim, 28, ClientSize.Height - 48);
            Rectangle close = new Rectangle(ClientSize.Width - 120, ClientSize.Height - 62, 92, 36);
            Theme.Button(g, close, "知道了", true, false, true);
        }
    }
}
