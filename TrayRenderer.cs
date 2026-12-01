using System.Drawing;
using System.Drawing.Drawing2D;
using WF = System.Windows.Forms;

namespace Switchboard
{
    /// <summary>Flat, rounded tray menu that follows light/dark mode.</summary>
    internal sealed class TrayRenderer : WF.ToolStripRenderer
    {
        static bool Dark => Theme.IsDark;
        static Color Bg => Dark ? Color.FromArgb(43, 43, 45) : Color.FromArgb(249, 249, 250);
        static Color Fg => Dark ? Color.FromArgb(245, 245, 247) : Color.FromArgb(29, 29, 31);
        static Color Sep => Dark ? Color.FromArgb(64, 64, 68) : Color.FromArgb(222, 222, 226);
        static Color Border => Dark ? Color.FromArgb(70, 70, 74) : Color.FromArgb(205, 205, 210);
        static Color Accent => Dark ? Color.FromArgb(10, 132, 255) : Color.FromArgb(0, 122, 255);

        protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(Bg);
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
        {
            using var p = new Pen(Border);
            var r = e.AffectedBounds;
            e.Graphics.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        protected override void OnRenderImageMargin(WF.ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(Bg);
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
            using var path = Rounded(r, 5);
            using var b = new SolidBrush(Accent);
            g.FillPath(b, path);
        }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected && e.Item.Enabled ? Color.White : Fg;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(WF.ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            using var p = new Pen(e.Item.Selected ? Color.White : Fg, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, s = r.Height / 4f;
            g.DrawLines(p, new[] { new PointF(cx - s, cy), new PointF(cx - s / 3f, cy + s * 0.75f), new PointF(cx + s, cy - s * 0.8f) });
        }

        protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
        {
            using var p = new Pen(Sep);
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
