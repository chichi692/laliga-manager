using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace FiveLeagues
{
    /// <summary>
    /// 独立设置页：界面缩放、数据位置、版本更新说明和本地数据目录。
    /// 设置文件固定留在用户目录，账号和存档可以放到用户/程序/自定义目录。
    /// </summary>
    public class SettingsView : AppView
    {
        private const int Pad = 30;

        private int pendingMode;
        private string pendingCustom;

        public override string Title { get { return "设置"; } }
        public override string NavKey { get { return "settings"; } }

        public SettingsView(MainForm app) : base(app)
        {
            pendingMode = DataLocation.ActiveMode;
            pendingCustom = AppSettings.CustomDataRoot ?? "";
        }

        protected override void Render(Graphics g)
        {
            int W = Width;
            int contentWidth = W - Pad * 2;
            // 最小逻辑宽度由 MainForm 的缩放下限保证（约 888），固定左栏后右栏仍有 450+。
            int leftWidth = 400;
            int gap = 16;
            int rightWidth = Math.Max(260, contentWidth - leftWidth - gap);
            int top = 132;

            Theme.Text(g, "PREFERENCES · 显示与版本", Theme.FB(8.2f), Theme.Gold, Pad, 16);
            Theme.Text(g, "设置", Theme.FB(23f), Theme.Ink, Pad, 40);
            Theme.Text(g, "调整界面缩放、数据位置和版本信息。设置文件固定保存在系统用户目录。",
                Theme.F(9.0f), Theme.Muted, Pad, 92);

            int scaleHeight = 244;
            DrawScaleCard(g, new Rectangle(Pad, top, leftWidth, scaleHeight));

            int dataHeight = 316;
            int dataTop = top + scaleHeight + gap;
            DrawDataCard(g, new Rectangle(Pad, dataTop, leftWidth, dataHeight));

            int leftTotal = scaleHeight + gap + dataHeight;
            int notesWidth = rightWidth - 40;
            float notesHeight = MeasureReleaseNotes(g, notesWidth);
            int rightHeight = Math.Max(leftTotal, 462);
            rightHeight = Math.Max(rightHeight, (int)Math.Ceiling(106 + notesHeight + 26));
            DrawVersionCard(g, new Rectangle(Pad + leftWidth + gap, top, rightWidth, rightHeight));

            ContentHeight = Math.Max(Height, top + Math.Max(leftTotal, rightHeight) + 44);
        }

        private void DrawScaleCard(Graphics g, Rectangle card)
        {
            Theme.Card(g, card, 16);
            Theme.Text(g, "界面缩放", Theme.FB(13f), Theme.Ink, card.X + 20, card.Y + 14);
            Theme.Text(g, "字号、间距和面板一起缩放，立即生效。", Theme.F(8.0f), Theme.Muted, card.X + 20, card.Y + 46);
            Theme.Text(g, "快捷键 Ctrl + / Ctrl - / Ctrl 0", Theme.F(7.4f), Theme.Dim, card.X + 20, card.Y + 66);

            int inner = card.Width - 40;
            int tileWidth = (inner - 10) / 2;
            int tileHeight = 52;
            int firstY = card.Y + 92;
            for (int i = 0; i < AppSettings.ScaleValues.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rectangle tile = new Rectangle(card.X + 20 + col * (tileWidth + 10),
                    firstY + row * (tileHeight + 10), tileWidth, tileHeight);
                DrawScaleTile(g, tile, i);
            }

            int selected = AppSettings.Clamp(AppSettings.ScaleIndex);
            Theme.Text(g, "当前档位：" + AppSettings.ScaleNames[selected] + " " + AppSettings.ScaleTags[selected],
                Theme.F(7.8f), Theme.Gold, card.X + 20, card.Y + card.Height - 30);
        }

        private void DrawScaleTile(Graphics g, Rectangle rect, int index)
        {
            bool selected = AppSettings.Clamp(AppSettings.ScaleIndex) == index;
            string key = "scale-" + index;
            bool hover = Hover(key);
            Color fill = selected ? UiColor.Alpha(Theme.Gold, 28) : (hover ? Theme.Panel3 : Theme.Panel2);
            Color border = selected ? Theme.Gold : (hover ? Theme.Line : Theme.LineSoft);
            Theme.FillRounded(g, rect, 10, fill);
            Theme.StrokeRounded(g, rect, 10, border, selected ? 1.5f : 1f);
            Theme.Text(g, AppSettings.ScaleNames[index], selected ? Theme.FB(10.2f) : Theme.F(10.2f),
                Theme.Ink, rect.X + 12, rect.Y + 8);
            Theme.Text(g, AppSettings.ScaleTags[index], Theme.F(8.4f),
                selected ? Theme.Gold : Theme.Muted, rect.X + 12, rect.Y + 29);

            Rectangle dot = new Rectangle(rect.Right - 30, rect.Y + 18, 16, 16);
            if (selected)
            {
                Theme.FillRounded(g, dot, 8, Theme.Gold);
                Theme.Center(g, "✓", Theme.FB(7.5f), Color.FromArgb(20, 24, 32), dot);
            }
            else
            {
                Theme.StrokeRounded(g, dot, 8, Theme.Line, 1);
            }

            int captured = index;
            AddHit(key, rect, delegate
            {
                AppSettings.SetScaleIndex(captured);
                AppSettings.Save();
                App.ApplyUiScale();
                App.ShowToast("界面缩放：" + AppSettings.ScaleNames[captured] + " " + AppSettings.ScaleTags[captured]);
            });
        }

        private void DrawDataCard(Graphics g, Rectangle card)
        {
            Theme.Card(g, card, 16);
            Theme.Text(g, "数据位置", Theme.FB(13f), Theme.Ink, card.X + 20, card.Y + 14);

            int active = Math.Max(DataLocation.User, Math.Min(DataLocation.Custom, DataLocation.ActiveMode));
            string tag = "当前：" + DataLocation.ModeNames[active];
            if (AppSettings.DataMode == DataLocation.Auto) tag += " · 自动";
            Theme.Right(g, tag, Theme.F(7.4f), Theme.Dim, new Rectangle(card.Right - 200, card.Y + 16, 180, 20));

            Theme.Text(g, "账号、存档和备份放在哪里。", Theme.F(7.6f), Theme.Muted, card.X + 20, card.Y + 48);
            Theme.Text(g, "迁移前备份目标；设置文件留在用户目录。", Theme.F(7.0f), Theme.Dim, card.X + 20, card.Y + 66);

            int inner = card.Width - 40;
            int tileWidth = (inner - 20) / 3;
            for (int i = 0; i < 3; i++)
            {
                int mode = i + 1;
                Rectangle tile = new Rectangle(card.X + 20 + i * (tileWidth + 10), card.Y + 92, tileWidth, 52);
                DrawDataTile(g, tile, mode);
            }

            string currentPath = ShortRoot(Storage.BaseRoot);
            string target = DataLocation.TargetRoot(pendingMode, pendingCustom);
            bool hasTarget = !string.IsNullOrEmpty(target);
            string targetPath = hasTarget ? ShortRoot(target) : "尚未选择自定义目录";
            bool same = hasTarget && DataLocation.SamePath(target, Storage.BaseRoot);

            Theme.Text(g, "当前", Theme.F(7.2f), Theme.Dim, card.X + 20, card.Y + 150);
            Theme.Text(g, "目标", Theme.F(7.2f), same ? Theme.Dim : Theme.Gold, card.X + 20, card.Y + 170);
            Theme.Text(g, currentPath, Theme.F(7.2f), Theme.Muted,
                new RectangleF(card.X + 56, card.Y + 150, inner - 36, 20));
            Theme.Text(g, targetPath, Theme.F(7.2f), same ? Theme.Muted : Theme.Gold,
                new RectangleF(card.X + 56, card.Y + 170, inner - 36, 20));

            if (!string.IsNullOrEmpty(DataLocation.FallbackReason))
                Theme.Text(g, "注意：" + DataLocation.FallbackReason, Theme.F(7.0f), Theme.Orange,
                    new RectangleF(card.X + 20, card.Y + 190, inner, 20));
            else
                Theme.Text(g, "点选位置后，用「迁移到此位置」切换。", Theme.F(7.0f), Theme.Dim,
                    new RectangleF(card.X + 20, card.Y + 190, inner, 20));

            int buttonWidth = (inner - 10) / 2;
            int firstButtonY = card.Bottom - 88;
            Rectangle custom = new Rectangle(card.X + 20, firstButtonY, buttonWidth, 34);
            Theme.Button(g, custom, "选择自定义目录", false, Hover("data-custom"), true);
            AddHit("data-custom", custom, ChooseCustomFolder);

            Rectangle openData = new Rectangle(custom.Right + 10, firstButtonY, buttonWidth, 34);
            Theme.Button(g, openData, "打开数据文件夹", false, Hover("open-data"), true);
            AddHit("open-data", openData, OpenDataFolder);

            Rectangle migrate = new Rectangle(card.X + 20, firstButtonY + 44, buttonWidth, 34);
            bool canMigrate = pendingMode != DataLocation.Custom || !string.IsNullOrEmpty(pendingCustom);
            Theme.Button(g, migrate, "迁移到此位置", true, Hover("data-migrate"), canMigrate);
            if (canMigrate) AddHit("data-migrate", migrate, MigratePending);

            Rectangle help = new Rectangle(migrate.Right + 10, firstButtonY + 44, buttonWidth, 34);
            Theme.Button(g, help, "帮助与上手", false, Hover("open-help"), true);
            AddHit("open-help", help, delegate { App.ShowHelp(); });
        }

        private void DrawDataTile(Graphics g, Rectangle rect, int mode)
        {
            string key = "data-mode-" + mode;
            bool selected = pendingMode == mode;
            bool hover = Hover(key);
            Color fill = selected ? UiColor.Alpha(Theme.Gold, 28) : (hover ? Theme.Panel3 : Theme.Panel2);
            Color border = selected ? Theme.Gold : (hover ? Theme.Line : Theme.LineSoft);
            Theme.FillRounded(g, rect, 10, fill);
            Theme.StrokeRounded(g, rect, 10, border, selected ? 1.5f : 1f);

            string name = mode == DataLocation.Program ? "程序目录" : mode == DataLocation.Custom ? "自定义" : "用户目录";
            string sub = mode == DataLocation.Program ? "便携" : mode == DataLocation.Custom ? "自选" : "默认";
            Theme.Text(g, name, selected ? Theme.FB(9.0f) : Theme.F(9.0f), Theme.Ink, rect.X + 10, rect.Y + 8);
            Theme.Text(g, sub, Theme.F(7.2f), selected ? Theme.Gold : Theme.Muted, rect.X + 10, rect.Y + 28);

            int captured = mode;
            AddHit(key, rect, delegate
            {
                if (captured == DataLocation.Custom && string.IsNullOrEmpty(pendingCustom))
                {
                    ChooseCustomFolder();
                    return;
                }
                pendingMode = captured;
                Invalidate();
            });
        }

        private void ChooseCustomFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择账号和存档的保存文件夹";
                dialog.ShowNewFolderButton = true;
                if (!string.IsNullOrEmpty(pendingCustom) && Directory.Exists(pendingCustom))
                    dialog.SelectedPath = pendingCustom;
                else
                    dialog.SelectedPath = Storage.BaseRoot;
                if (dialog.ShowDialog(App) != DialogResult.OK) return;
                pendingMode = DataLocation.Custom;
                pendingCustom = dialog.SelectedPath;
                Invalidate();
            }
        }

        private void MigratePending()
        {
            string target = DataLocation.TargetRoot(pendingMode, pendingCustom);
            if (string.IsNullOrEmpty(target))
            {
                App.ShowToast("请先选择自定义目录");
                return;
            }
            if (pendingMode == DataLocation.Custom && string.IsNullOrEmpty(pendingCustom))
            {
                App.ShowToast("请先选择自定义目录");
                return;
            }

            // 同目录只更新模式（例如把“自动”固定成“程序目录”），不复制，也不弹确认。
            if (DataLocation.SamePath(target, Storage.BaseRoot))
            {
                string applied;
                if (!DataLocation.ApplyMode(pendingMode, pendingCustom, out applied))
                {
                    MessageBox.Show(App, applied, "无法切换数据位置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                RefreshPending();
                App.ShowToast("数据位置：" + DataLocation.ModeNames[DataLocation.ActiveMode]);
                return;
            }

            string info = "把账号和存档复制到：\n" + target + "\n\n";
            info += DataLocation.HasData(target)
                ? "目标目录已有数据，会先自动备份到旁边的带时间戳文件夹。\n"
                : "目标目录为空。\n";
            info += "确定继续吗？";
            if (MessageBox.Show(App, info, "迁移数据位置", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string message;
            if (!DataLocation.ApplyMode(pendingMode, pendingCustom, out message))
            {
                MessageBox.Show(App, message, "迁移失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            App.SaveCareer(true);
            RefreshPending();
            App.ShowToast("已迁移：" + DataLocation.ModeNames[DataLocation.ActiveMode]);
        }

        private void RefreshPending()
        {
            pendingMode = DataLocation.ActiveMode;
            pendingCustom = AppSettings.CustomDataRoot ?? "";
            Invalidate();
        }

        private float MeasureReleaseNotes(Graphics g, int width)
        {
            float y = 0;
            Font itemFont = Theme.F(7.8f);
            for (int i = 0; i < AppInfo.Releases.Length; i++)
            {
                y += 20;
                for (int j = 0; j < AppInfo.Releases[i].Items.Length; j++)
                {
                    SizeF size = g.MeasureString("·" + AppInfo.Releases[i].Items[j], itemFont, Math.Max(10, width - 6));
                    y += size.Height + 2;
                }
                y += 10;
            }
            return y;
        }

        private void DrawVersionCard(Graphics g, Rectangle card)
        {
            Theme.Card(g, card, 16);
            Theme.Text(g, "版本与更新", Theme.FB(13f), Theme.Ink, card.X + 20, card.Y + 14);

            Rectangle badge = new Rectangle(card.X + 20, card.Y + 46, 104, 34);
            Theme.FillRounded(g, badge, 17, UiColor.Alpha(Theme.Gold, 30));
            Theme.StrokeRounded(g, badge, 17, UiColor.Alpha(Theme.Gold, 100), 1);
            Theme.Center(g, "v" + AppInfo.Version, Theme.FB(10.0f), Theme.Gold, badge);
            Theme.Text(g, "离线原生版 · 2026-27 赛季", Theme.F(8.0f), Theme.Muted, badge.Right + 14, badge.Y + 10);
            Theme.Divider(g, card.X + 20, card.Y + 94, card.Right - 20);

            float x = card.X + 20;
            float y = card.Y + 106;
            float textWidth = card.Width - 40;
            for (int i = 0; i < AppInfo.Releases.Length; i++)
            {
                ReleaseNote release = AppInfo.Releases[i];
                Theme.Text(g, "v" + release.Version, Theme.FB(9.0f), Theme.Gold, x, y);
                Theme.Text(g, "· " + release.Title, Theme.FB(9.0f), Theme.Ink, x + 46, y);
                y += 20;
                for (int j = 0; j < release.Items.Length; j++)
                {
                    float height = Paragraph(g, "· " + release.Items[j], Theme.F(7.8f), Theme.Muted, x + 6, y, textWidth - 6);
                    y += height + 2;
                }
                y += 10;
            }
        }

        private void OpenDataFolder()
        {
            try
            {
                Directory.CreateDirectory(Storage.BaseRoot);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Storage.BaseRoot + "\"");
            }
            catch (Exception error)
            {
                App.ShowToast("无法打开文件夹：" + error.Message);
            }
        }

        private float Paragraph(Graphics g, string text, Font font, Color color, float x, float y, float width)
        {
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Trimming = StringTrimming.EllipsisCharacter;
                SizeF size = g.MeasureString(text, font, (int)Math.Max(10, width));
                g.DrawString(text, font, brush, new RectangleF(x, y, width, size.Height + 2), format);
                return size.Height;
            }
        }

        private string ShortRoot(string root)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(root) && !string.IsNullOrEmpty(local) &&
                root.StartsWith(local, StringComparison.OrdinalIgnoreCase))
                return "%LOCALAPPDATA%" + root.Substring(local.Length);
            return root;
        }
    }
}
