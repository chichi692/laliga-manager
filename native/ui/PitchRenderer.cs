using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FiveLeagues
{
    /// <summary>
    /// 105×68 的横向球场。所有坐标按真实比例绘制，避免出现“球门在长边”的错误形状。
    /// </summary>
    public static class PitchRenderer
    {
        public static Rectangle Fit(Rectangle available)
        {
            double ratio = 105.0 / 68.0;
            int width = available.Width;
            int height = (int)Math.Round(width / ratio);
            if (height > available.Height)
            {
                height = available.Height;
                width = (int)Math.Round(height * ratio);
            }
            return new Rectangle(
                available.X + (available.Width - width) / 2,
                available.Y + (available.Height - height) / 2,
                width, height);
        }

        public static void DrawField(Graphics g, Rectangle field, Color homePrimary, Color awayPrimary)
        {
            using (LinearGradientBrush brush = new LinearGradientBrush(field, Color.FromArgb(27, 108, 72), Color.FromArgb(13, 63, 45), 0f))
                g.FillRectangle(brush, field);

            for (int i = 0; i < 12; i++)
            {
                if (i % 2 == 0) continue;
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(12, 255, 255, 255)))
                    g.FillRectangle(brush, field.X + i * field.Width / 12, field.Y, field.Width / 12, field.Height);
            }

            using (Pen line = new Pen(Color.FromArgb(155, 230, 242, 230), 1.4f))
            {
                g.DrawRectangle(line, field);
                g.DrawLine(line, field.X + field.Width / 2, field.Y, field.X + field.Width / 2, field.Bottom);
                int circle = (int)(field.Height * 9.15 / 68.0 * 2);
                g.DrawEllipse(line, field.X + field.Width / 2 - circle / 2, field.Y + field.Height / 2 - circle / 2, circle, circle);
                g.FillEllipse(Brushes.White, field.X + field.Width / 2 - 2, field.Y + field.Height / 2 - 2, 4, 4);

                int penaltyW = (int)(field.Width * 16.5 / 105.0);
                int penaltyH = (int)(field.Height * 40.3 / 68.0);
                int sixW = (int)(field.Width * 5.5 / 105.0);
                int sixH = (int)(field.Height * 18.32 / 68.0);
                int goalH = (int)(field.Height * 7.32 / 68.0);
                int goalDepth = Math.Max(5, field.Width / 70);
                int py = field.Y + (field.Height - penaltyH) / 2;
                int sy = field.Y + (field.Height - sixH) / 2;
                int gy = field.Y + (field.Height - goalH) / 2;

                g.DrawRectangle(line, field.X, py, penaltyW, penaltyH);
                g.DrawRectangle(line, field.X, sy, sixW, sixH);
                g.DrawRectangle(line, field.Right - penaltyW, py, penaltyW, penaltyH);
                g.DrawRectangle(line, field.Right - sixW, sy, sixW, sixH);
                g.DrawRectangle(line, field.X - goalDepth, gy, goalDepth, goalH);
                g.DrawRectangle(line, field.Right, gy, goalDepth, goalH);

                int spot = (int)(field.Width * 11.0 / 105.0);
                g.FillEllipse(Brushes.White, field.X + spot - 2, field.Y + field.Height / 2 - 2, 4, 4);
                g.FillEllipse(Brushes.White, field.Right - spot - 2, field.Y + field.Height / 2 - 2, 4, 4);
            }
        }

        /// <summary>阵型坐标是纵向的（本方球门在下方），这里转成横向球场。</summary>
        public static PointF FormationPoint(Rectangle field, PointF source, bool home)
        {
            float x = home
                ? 0.06f + (1f - source.Y) * 0.88f
                : 0.94f - (source.Y) * 0.88f;
            float y = 0.08f + source.X * 0.84f;
            return new PointF(field.X + x * field.Width, field.Y + y * field.Height);
        }

        public static void DrawTeam(Graphics g, Rectangle field, List<Player> xi, string formation, bool home, Color primary, Color secondary, bool showNames)
        {
            if (xi == null || xi.Count == 0) return;
            PointF[] coords = Formations.Coordinates(formation);
            for (int i = 0; i < xi.Count && i < coords.Length; i++)
            {
                PointF point = FormationPoint(field, coords[i], home);
                Color fill = primary;
                double luminance = 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B;
                Color ink = luminance > 168 ? Color.FromArgb(20, 26, 38) : Color.White;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
                    g.FillEllipse(shadow, point.X - 9, point.Y - 8, 20, 20);
                using (SolidBrush brush = new SolidBrush(fill))
                    g.FillEllipse(brush, point.X - 10, point.Y - 10, 20, 20);
                Color outline = luminance > 200 ? Color.FromArgb(34, 58, 78) : Color.FromArgb(235, 255, 255, 255);
                using (Pen pen = new Pen(outline, 1.6f))
                    g.DrawEllipse(pen, point.X - 10, point.Y - 10, 20, 20);
                Theme.Center(g, xi[i].Position, Theme.FB(6.2f), ink, new Rectangle((int)point.X - 14, (int)point.Y - 8, 28, 16));
                if (showNames)
                {
                    Rectangle label = new Rectangle((int)point.X - 42, (int)point.Y + 12, 84, 14);
                    using (SolidBrush back = new SolidBrush(Color.FromArgb(150, 7, 12, 22)))
                        g.FillRectangle(back, label);
                    Theme.Center(g, TextUtil.Short(xi[i].Name, 8), Theme.F(6.2f), Color.White, label);
                }
            }
        }

        public static void DrawScene(Graphics g, Rectangle field, Scene scene, string attackingTeamId, Color homePrimary, Color awayPrimary, bool flip)
        {
            if (scene == null) return;
            Func<PointF, PointF> map = delegate(PointF point)
            {
                return ToPoint(field, new PointF(flip ? 1 - point.X : point.X, point.Y));
            };
            using (Pen path = new Pen(Color.FromArgb(190, 255, 224, 150), 2.0f))
            {
                path.DashStyle = DashStyle.Dash;
                for (int i = 1; i < scene.BallPath.Count; i++)
                    g.DrawLine(path, map(scene.BallPath[i - 1]), map(scene.BallPath[i]));
            }
            foreach (ScenePlayer player in scene.Players)
            {
                PointF p = map(new PointF(player.X, player.Y));
                Color color = player.Role == "keeper" ? Theme.Gold : player.TeamId == attackingTeamId ? homePrimary : awayPrimary;
                using (SolidBrush brush = new SolidBrush(color))
                    g.FillEllipse(brush, p.X - 6, p.Y - 6, 12, 12);
                using (Pen outline = new Pen(Color.FromArgb(210, 255, 255, 255), 1))
                    g.DrawEllipse(outline, p.X - 6, p.Y - 6, 12, 12);
            }
            PointF shot = map(scene.Shot);
            using (SolidBrush ball = new SolidBrush(Color.White))
                g.FillEllipse(ball, shot.X - 4, shot.Y - 4, 8, 8);
            using (Pen ring = new Pen(Color.FromArgb(230, 255, 215, 120), 1.5f))
                g.DrawEllipse(ring, shot.X - 13, shot.Y - 13, 26, 26);
        }

        private static PointF ToPoint(Rectangle field, PointF point)
        {
            return new PointF(field.X + point.X * field.Width, field.Y + point.Y * field.Height);
        }
    }
}
