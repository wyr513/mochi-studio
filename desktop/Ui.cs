using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace MochiDesk
{
    public static class Ui
    {
        public static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            if (rad <= 0) { p.AddRectangle(r); return p; }
            int d = Math.Max(2, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void DoubleBuffer(Control c)
        {
            try
            {
                var pi = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(c, true, null);
            }
            catch { }
        }

        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    public class RoundButton : Control
    {
        public Color HoverColor = Color.FromArgb(240, 244, 252);
        public Color GlyphColor = Color.FromArgb(83, 103, 232);
        public bool Pill = true;
        public bool Filled = false;
        public Color FillColor = Color.White;
        bool over, down;

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 8.5f);
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            int rad = Pill ? Height / 2 : 10;
            using (var gp = Ui.Round(r, rad))
            {
                Color fill = Filled ? FillColor : Color.White;
                if (over) fill = Ui.Blend(fill, Color.FromArgb(83, 103, 232), Filled ? .08 : .06);
                if (down) fill = Ui.Blend(fill, Color.FromArgb(83, 103, 232), .14);
                using (var b = new SolidBrush(fill)) g.FillPath(b, gp);
                if (!Filled && !over)
                {
                    using (var pen = new Pen(Color.FromArgb(234, 237, 245), 1f)) g.DrawPath(pen, gp);
                }
            }
            TextRenderer.DrawText(g, Text, Font, r, GlyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    public class RoundedPanel : Panel
    {
        public int Radius = 12;
        public Color Fill = Color.White;
        public Color Border = Color.Transparent;
        public int BorderWidth = 1;

        public RoundedPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.White;
        }

        public void PaintMe(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.None;
            using (var bb = new SolidBrush(Color.White)) g.FillRectangle(bb, ClientRectangle);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var gp = Ui.Round(r, Radius))
            {
                using (var b = new SolidBrush(Fill)) g.FillPath(b, gp);
                if (Border.A > 0)
                {
                    using (var pen = new Pen(Border, BorderWidth)) g.DrawPath(pen, gp);
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { PaintMe(e.Graphics); }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); }
    }
}
