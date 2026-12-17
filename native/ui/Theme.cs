using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FiveLeagues
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(9, 15, 27);
        public static readonly Color BgSoft = Color.FromArgb(12, 20, 35);
        public static readonly Color Sidebar = Color.FromArgb(7, 12, 22);
        public static readonly Color Panel = Color.FromArgb(17, 27, 46);
        public static readonly Color Panel2 = Color.FromArgb(22, 35, 58);
        public static readonly Color Panel3 = Color.FromArgb(28, 44, 72);
        public static readonly Color Line = Color.FromArgb(38, 55, 84);
        public static readonly Color LineSoft = Color.FromArgb(28, 43, 68);
        public static readonly Color Ink = Color.FromArgb(233, 239, 249);
        public static readonly Color Muted = Color.FromArgb(143, 161, 188);
        public static readonly Color Dim = Color.FromArgb(94, 113, 142);
        public static readonly Color Gold = Color.FromArgb(232, 180, 90);
        public static readonly Color GoldDeep = Color.FromArgb(193, 139, 48);
        public static readonly Color Green = Color.FromArgb(57, 197, 138);
        public static readonly Color Red = Color.FromArgb(240, 97, 109);
        public static readonly Color Blue = Color.FromArgb(76, 141, 255);
        public static readonly Color Purple = Color.FromArgb(151, 118, 255);
        public static readonly Color Orange = Color.FromArgb(242, 147, 84);

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();
        private static readonly Dictionary<string, Font> FontCacheLight = new Dictionary<string, Font>();

        public static Font F(float size)
        {
            return F(size, FontStyle.Regular);
        }

        public static Font FB(float size)
        {
            return F(size, FontStyle.Bold);
        }

        public static Font F(float size, FontStyle style)
        {
            string key = size.ToString("0.##") + "/" + (int)style;
            Font font;
            if (FontCache.TryGetValue(key, out font)) return font;
            font = new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
            FontCache[key] = font;
            return font;
        }

        public static void Text(Graphics g, string text, Font font, Color color, float x, float y)
        {
            using (SolidBrush brush = new SolidBrush(color))
                g.DrawString(text ?? "", font, brush, x, y);
        }

        public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect)
        {
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.LineAlignment = StringAlignment.Near;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, brush, rect, format);
            }
        }

        public static void Center(Graphics g, string text, Font font, Color color, Rectangle rect)
        {
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, brush, rect, format);
            }
        }

        public static void Right(Graphics g, string text, Font font, Color color, Rectangle rect)
        {
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Far;
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, brush, rect, format);
            }
        }

        public static string Ellipsis(Graphics g, string text, Font font, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (g.MeasureString(text, font).Width <= maxWidth) return text;
            string result = text;
            while (result.Length > 1 && g.MeasureString(result + "…", font).Width > maxWidth)
                result = result.Substring(0, result.Length - 1);
            return result + "…";
        }

        public static GraphicsPath Rounded(Rectangle rect, int radius)
        {
            return Rounded(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), radius);
        }

        public static GraphicsPath Rounded(RectangleF rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Max(1, radius * 2f);
            if (radius <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, Rectangle rect, int radius, Color color)
        {
            using (GraphicsPath path = Rounded(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        public static void FillRounded(Graphics g, RectangleF rect, int radius, Color color)
        {
            using (GraphicsPath path = Rounded(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        public static void StrokeRounded(Graphics g, Rectangle rect, int radius, Color color, float width)
        {
            using (GraphicsPath path = Rounded(rect, radius))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        public static void StrokeRounded(Graphics g, RectangleF rect, int radius, Color color, float width)
        {
            using (GraphicsPath path = Rounded(rect, radius))
            using (Pen pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        public static void Card(Graphics g, Rectangle rect, int radius)
        {
            FillRounded(g, new Rectangle(rect.X + 2, rect.Y + 3, rect.Width, rect.Height), radius, Color.FromArgb(55, 0, 0, 0));
            FillRounded(g, rect, radius, Panel);
            StrokeRounded(g, rect, radius, LineSoft, 1);
        }

        public static void Card(Graphics g, Rectangle rect, Color fill, Color border)
        {
            FillRounded(g, rect, 14, fill);
            StrokeRounded(g, rect, 14, border, 1);
        }

        public static void Divider(Graphics g, int x1, int y, int x2)
        {
            using (Pen pen = new Pen(LineSoft))
                g.DrawLine(pen, x1, y, x2, y);
        }

        public static Color Hover(Color color, double amount)
        {
            return UiColor.Mix(color, Color.White, amount);
        }

        public static void Button(Graphics g, Rectangle rect, string text, bool primary, bool hover, bool enabled)
        {
            Color fill;
            Color border;
            Color foreground;
            if (!enabled)
            {
                fill = Color.FromArgb(24, 36, 58);
                border = Color.FromArgb(34, 48, 74);
                foreground = Dim;
            }
            else if (primary)
            {
                fill = hover ? UiColor.Mix(Gold, Color.White, 0.12) : Gold;
                border = hover ? Color.FromArgb(255, 214, 140) : GoldDeep;
                foreground = Color.FromArgb(20, 24, 32);
            }
            else
            {
                fill = hover ? Panel3 : Panel2;
                border = hover ? Color.FromArgb(80, 108, 150) : Line;
                foreground = Ink;
            }
            FillRounded(g, rect, 9, fill);
            StrokeRounded(g, rect, 9, border, 1);
            Center(g, text, FB(9.2f), foreground, rect);
        }

        public static void GhostButton(Graphics g, Rectangle rect, string text, bool hover)
        {
            if (hover) FillRounded(g, rect, 8, Panel2);
            Center(g, text, F(9.0f), hover ? Ink : Muted, rect);
        }

        public static void Badge(Graphics g, Rectangle rect, string text, Color color, bool filled)
        {
            if (filled)
            {
                FillRounded(g, rect, rect.Height / 2, UiColor.Alpha(color, 42));
                StrokeRounded(g, rect, rect.Height / 2, UiColor.Alpha(color, 110), 1);
            }
            Center(g, text, FB(8.2f), color, rect);
        }

        public static void Pill(Graphics g, Rectangle rect, string text, Color color)
        {
            FillRounded(g, rect, rect.Height / 2, UiColor.Alpha(color, 26));
            StrokeRounded(g, rect, rect.Height / 2, UiColor.Alpha(color, 80), 1);
            Center(g, text, F(8.4f), color, rect);
        }

        public static void Position(Graphics g, Rectangle rect, string position)
        {
            Color color = PositionColor(position);
            FillRounded(g, rect, 5, UiColor.Alpha(color, 34));
            Center(g, position, FB(7.8f), color, rect);
        }

        public static Color PositionColor(string position)
        {
            if (position == "GK") return Gold;
            string group = Positions.Group(position);
            if (group == "DEF") return Blue;
            if (group == "MID") return Green;
            return Red;
        }

        public static void Bar(Graphics g, Rectangle rect, double value, double max, Color color)
        {
            FillRounded(g, rect, rect.Height / 2, Color.FromArgb(30, 45, 68));
            double ratio = Math.Max(0, Math.Min(1, value / Math.Max(1, max)));
            int width = (int)(rect.Width * ratio);
            if (width > 2)
                FillRounded(g, new Rectangle(rect.X, rect.Y, width, rect.Height), rect.Height / 2, color);
        }

        public static void FormBadge(Graphics g, Rectangle rect, string result)
        {
            Color color = result == "W" ? Green : result == "D" ? Muted : Red;
            FillRounded(g, rect, 5, UiColor.Alpha(color, 32));
            Center(g, result, FB(7.5f), color, rect);
        }

        public static void SectionTitle(Graphics g, string kicker, string title, string subtitle, int x, int y, int width)
        {
            Text(g, kicker.ToUpperInvariant(), FB(8.0f), Gold, x, y);
            Text(g, title, FB(18.5f), Ink, x, y + 16);
            if (!string.IsNullOrEmpty(subtitle))
                Text(g, subtitle, F(9.2f), Muted, x, y + 48);
        }

        public static void Shield(Graphics g, Rectangle rect, Color primary, Color secondary, string label, bool big)
        {
            int cx = rect.X + rect.Width / 2;
            int cy = rect.Y + rect.Height / 2;
            int size = Math.Min(rect.Width, rect.Height);
            Rectangle shield = new Rectangle(cx - size / 2, cy - size / 2, size, size);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(new PointF[] {
                    new PointF(shield.Left, shield.Top + size * 0.12f),
                    new PointF(shield.Left + size * 0.5f, shield.Top),
                    new PointF(shield.Right, shield.Top + size * 0.12f),
                    new PointF(shield.Right, shield.Top + size * 0.56f),
                    new PointF(shield.Left + size * 0.5f, shield.Bottom),
                    new PointF(shield.Left, shield.Top + size * 0.56f)
                });
                using (SolidBrush brush = new SolidBrush(primary))
                    g.FillPath(brush, path);
                using (Pen pen = new Pen(UiColor.Mix(primary, Color.White, 0.35), 1))
                    g.DrawPath(pen, path);
            }
            string small = label.Length > 2 ? label.Substring(0, 2) : label;
            if (size < 30 && small.Length > 1) small = small.Substring(0, 1);
            double luminance = 0.299 * primary.R + 0.587 * primary.G + 0.114 * primary.B;
            Color ink = luminance > 168 ? Color.FromArgb(22, 28, 40) : UiColor.Mix(primary, Color.White, 0.82);
            Rectangle labelRect = new Rectangle(shield.X - 3, shield.Y, shield.Width + 6, shield.Height);
            Center(g, small, FB(big ? 12f : size >= 34 ? 7.2f : 6.2f), ink, labelRect);
        }

        public static void DimScreen(Graphics g, Rectangle rect)
        {
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(185, 5, 9, 17)))
                g.FillRectangle(brush, rect);
        }

        private static Font iconFont;

        public static Font Icon(float size)
        {
            if (iconFont == null)
                iconFont = new Font("Segoe UI Symbol", size, FontStyle.Regular, GraphicsUnit.Point);
            return iconFont;
        }

        public static void Scroll(Graphics g, Rectangle track, int scrollY, int contentHeight, int viewHeight)
        {
            if (contentHeight <= viewHeight) return;
            FillRounded(g, track, 3, Color.FromArgb(22, 34, 54));
            int height = Math.Max(30, (int)(track.Height * (double)viewHeight / contentHeight));
            int maxScroll = Math.Max(1, contentHeight - viewHeight);
            int y = track.Y + (int)((track.Height - height) * (double)scrollY / maxScroll);
            FillRounded(g, new Rectangle(track.X, y, track.Width, height), 3, Color.FromArgb(70, 94, 126));
        }
    }

    public class Hit
    {
        public string Key;
        public Rectangle Rect;
        public Action Action;
        public bool Fixed;
    }

    public abstract class AppView : Control
    {
        protected readonly MainForm App;
        protected readonly World World;
        protected readonly List<Hit> Hits = new List<Hit>();
        protected string HoverKey = "";
        protected int ScrollY;
        protected int ContentHeight;
        protected bool ScrollEnabled = true;
        protected bool ShowScrollBar = true;
        protected bool OverlayActive;

        protected AppView(MainForm app)
        {
            App = app;
            World = app.World;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            TabStop = true;
        }

        public virtual string Title { get { return ""; } }
        public virtual string Subtitle { get { return ""; } }
        public virtual string NavKey { get { return ""; } }

        // 页面内部始终用逻辑像素绘制；布局、点击区域和滚动量都不必关心界面缩放。
        public new int Width { get { return (int)Math.Round(base.Width / AppSettings.UiScale); } }
        public new int Height { get { return (int)Math.Round(base.Height / AppSettings.UiScale); } }

        public virtual void OnEnter() { }
        public virtual void OnLeave() { }

        protected void AddHit(string key, Rectangle rect, Action action)
        {
            AddHit(key, rect, action, false);
        }

        protected void AddHit(string key, Rectangle rect, Action action, bool fixedPosition)
        {
            Hits.Add(new Hit { Key = key, Rect = rect, Action = action, Fixed = fixedPosition });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            Hits.Clear();
            ContentHeight = Height;

            float scale = (float)AppSettings.UiScale;
            GraphicsState state = g.Save();
            g.ScaleTransform(scale, scale);
            if (ScrollY > 0) g.TranslateTransform(0, -ScrollY);
            Render(g);
            g.Restore(state);

            GraphicsState overlay = g.Save();
            g.ScaleTransform(scale, scale);
            if (ShowScrollBar && ScrollEnabled)
                Theme.Scroll(g, new Rectangle(Width - 8, 14, 4, Height - 28), ScrollY, ContentHeight, Height);
            RenderFixed(g);
            g.Restore(overlay);
        }

        private Point LogicalPoint(Point physical)
        {
            double scale = AppSettings.UiScale;
            return new Point((int)Math.Round(physical.X / scale), (int)Math.Round(physical.Y / scale));
        }

        private Hit FindHit(Point physical, bool overlayBlocks)
        {
            Point logical = LogicalPoint(physical);
            Point scrolled = new Point(logical.X, logical.Y + ScrollY);
            foreach (Hit hit in Hits)
            {
                if (hit.Fixed && hit.Rect.Contains(logical)) return hit;
            }
            if (overlayBlocks && OverlayActive) return null;
            foreach (Hit hit in Hits)
            {
                if (!hit.Fixed && hit.Rect.Contains(scrolled)) return hit;
            }
            return null;
        }

        /// <summary>给自测用：把物理坐标换算成当前缩放下的点击目标。</summary>
        public string HitKeyAtForTest(int physicalX, int physicalY)
        {
            Hit hit = FindHit(new Point(physicalX, physicalY), false);
            return hit == null ? "" : hit.Key;
        }

        public Rectangle HitBoundsForTest(string key)
        {
            foreach (Hit hit in Hits)
                if (hit.Key == key) return hit.Rect;
            return Rectangle.Empty;
        }

        protected virtual void Render(Graphics g) { }
        protected virtual void RenderFixed(Graphics g) { }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hit target = FindHit(e.Location, false);
            string hover = target == null ? "" : target.Key;
            if (hover != HoverKey)
            {
                HoverKey = hover;
                Cursor = hover.Length > 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (HoverKey != "")
            {
                HoverKey = "";
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            Hit target = FindHit(e.Location, true);
            if (target == null) return;
            if (target.Action != null) target.Action();
            if (!IsDisposed) Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!ScrollEnabled || OverlayActive) return;
            int max = Math.Max(0, ContentHeight - Height);
            ScrollY = Math.Max(0, Math.Min(max, ScrollY - e.Delta));
            Invalidate();
        }

        protected bool Hover(string key)
        {
            return HoverKey == key;
        }

        public void ResetScroll()
        {
            ScrollY = 0;
        }

        public void ScrollToForTest(int y)
        {
            ScrollY = Math.Max(0, y);
        }
    }
}
