using System;
using System.Drawing;
using System.Windows.Forms;

namespace FiveLeagues
{
    public class SaveSlotForm : Form
    {
        private readonly World world;
        private readonly SaveGame current;
        private readonly SaveGame[] slots = new SaveGame[4];
        private int loadSlot;
        private string message = "";

        public int LoadSlot { get { return loadSlot; } }

        public SaveSlotForm(World world, SaveGame current)
        {
            this.world = world;
            this.current = current;
            Text = "存档槽";
            ClientSize = new Size(700, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            Paint += Render;
            MouseDown += OnClick;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            for (int i = 1; i <= 3; i++) slots[i] = Storage.LoadSlot(i);
        }

        private void Render(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            Theme.Text(g, "SAVE SLOTS · 多存档", Theme.FB(8f), Theme.Gold, 28, 20);
            Theme.Text(g, "存档槽", Theme.FB(22f), Theme.Ink, 28, 42);
            Theme.Text(g, "每个账号 3 个独立槽位；F5 仍快速保存当前生涯。", Theme.F(8.8f), Theme.Muted, 28, 80);

            for (int i = 1; i <= 3; i++)
            {
                Rectangle card = new Rectangle(28, 112 + (i - 1) * 112, ClientSize.Width - 56, 98);
                Theme.FillRounded(g, card, 10, Theme.Panel2);
                Theme.Text(g, "槽位 " + i, Theme.FB(9.2f), Theme.Gold, card.X + 16, card.Y + 12);
                if (slots[i] == null)
                {
                    Theme.Text(g, "空槽位", Theme.F(9f), Theme.Dim, card.X + 16, card.Y + 40);
                }
                else
                {
                    Team team = world.Team(slots[i].TeamId);
                    Theme.Text(g, (team != null ? team.Name : slots[i].TeamId) + " · " + slots[i].Season + "/" + (slots[i].Season + 1),
                        Theme.FB(10f), Theme.Ink, card.X + 16, card.Y + 36);
                    Theme.Text(g, "第 " + (slots[i].CurrentRound + 1) + " 轮 · " + (slots[i].Phase == "finished" ? "赛季结束" : "进行中"),
                        Theme.F(7.6f), Theme.Muted, card.X + 16, card.Y + 60);
                }
                Rectangle save = new Rectangle(card.Right - 300, card.Y + 26, 82, 32);
                Rectangle load = new Rectangle(card.Right - 210, card.Y + 26, 82, 32);
                Rectangle del = new Rectangle(card.Right - 120, card.Y + 26, 82, 32);
                bool has = slots[i] != null;
                Theme.Button(g, save, "保存", false, false, true);
                Theme.Button(g, load, "读取", false, false, has);
                Theme.Button(g, del, "删除", false, false, has);
            }

            Theme.Text(g, message, Theme.F(8.2f), message.StartsWith("已") ? Theme.Green : Theme.Red, 28, ClientSize.Height - 54);
            Rectangle close = new Rectangle(ClientSize.Width - 112, ClientSize.Height - 62, 84, 34);
            Theme.Button(g, close, "关闭", true, false, true);
        }

        private void OnClick(object sender, MouseEventArgs e)
        {
            if (e.X > ClientSize.Width - 120 && e.Y > ClientSize.Height - 66) { Close(); return; }
            for (int i = 1; i <= 3; i++)
            {
                int y = 112 + (i - 1) * 112;
                int right = ClientSize.Width - 28;
                if (e.Y >= y + 26 && e.Y <= y + 58)
                {
                    if (e.X >= right - 300 && e.X <= right - 218)
                    {
                        Storage.SaveSlot(current, i);
                        slots[i] = current;
                        message = "已保存到槽位 " + i;
                        Invalidate();
                    }
                    else if (e.X >= right - 210 && e.X <= right - 128 && slots[i] != null)
                    {
                        loadSlot = i;
                        DialogResult = DialogResult.OK;
                        Close();
                    }
                    else if (e.X >= right - 120 && e.X <= right - 38 && slots[i] != null)
                    {
                        Storage.DeleteSlot(i);
                        slots[i] = null;
                        message = "已删除槽位 " + i;
                        Invalidate();
                    }
                }
            }
        }
    }
}
