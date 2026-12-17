using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MochiDesk
{
    public class MenuEntry
    {
        public string Text;
        public Action Click;
        public bool Sep;
        public MenuEntry(string text, Action click) { Text = text; Click = click; }
        public static MenuEntry Separator() { var m = new MenuEntry("", null); m.Sep = true; return m; }
    }

    public class PetMenuForm : Form
    {
        readonly List<MenuEntry> entries;
        readonly float k = 1f;
        readonly List<MenuEntry> rows = new List<MenuEntry>();
        readonly List<Rectangle> rowRects = new List<Rectangle>();
        int hover = -1;
        int shownAt = 0;
        const int ROW_H = 30, PAD_X = 14, PAD_Y = 6, SEP_H = 9;

        int P(int v) { return (int)Math.Round(v * k); }
        int P(float v) { return (int)Math.Round(v * k); }

        public PetMenuForm(List<MenuEntry> src)
        {
            entries = src;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            Text = "menu";
            KeyPreview = true;

            int width = P(150);
            try
            {
                using (Graphics g = CreateGraphics())
                {
                    foreach (MenuEntry it in src)
                    {
                        if (it.Sep) continue;
                        int tw = TextRenderer.MeasureText(g, it.Text, Font).Width;
                        if (tw + P(PAD_X * 2 + 18) > width) width = tw + P(PAD_X * 2 + 18);
                    }
                }
            }
            catch { }

            int y = P(PAD_Y);
            foreach (MenuEntry it in src)
            {
                if (it.Sep)
                {
                    rows.Add(null);
                    rowRects.Add(new Rectangle(P(PAD_X), y, width - P(PAD_X * 2), P(1)));
                    y += P(SEP_H);
                }
                else
                {
                    rows.Add(it);
                    rowRects.Add(new Rectangle(0, y, width, P(ROW_H)));
                    y += P(ROW_H);
                }
            }
            ClientSize = new Size(width, y + P(PAD_Y));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            try { Capture = false; } catch { }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (Visible) Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Color.White)) g.FillRectangle(bg, ClientRectangle);
            using (var pen = new Pen(Color.FromArgb(226, 229, 238), Math.Max(1f, k)))
            using (var gp = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), P(12)))
                g.DrawPath(pen, gp);
            for (int i = 0; i < rows.Count; i++)
            {
                MenuEntry it = rows[i];
                Rectangle r = rowRects[i];
                if (it == null)
                {
                    using (var sep = new Pen(Color.FromArgb(238, 240, 246), 1f))
                        g.DrawLine(sep, r.X, r.Y, r.Right, r.Y);
                    continue;
                }
                bool enabled = it.Click != null;
                if (i == hover && enabled)
                {
                    using (var hb = new SolidBrush(Color.FromArgb(240, 243, 252)))
                    using (var hg = Ui.Round(new Rectangle(P(4), r.Y, r.Width - P(8), r.Height), P(8)))
                        g.FillPath(hb, hg);
                }
                TextRenderer.DrawText(g, it.Text, Font, new Rectangle(r.X + P(PAD_X), r.Y, r.Width - P(PAD_X * 2), r.Height),
                    enabled ? Color.FromArgb(52, 58, 70) : Color.FromArgb(170, 176, 188),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = -1;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && rowRects[i].Contains(e.Location)) { idx = i; break; }
            }
            if (idx != hover) { hover = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (Environment.TickCount - shownAt < 250) return;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && rowRects[i].Contains(e.Location))
                {
                    MenuEntry it = rows[i];
                    Close();
                    try { if (it.Click != null) it.Click(); } catch { }
                    return;
                }
            }
            Close();
        }

        public void ShowAt(Point screen)
        {
            var wa = Screen.FromPoint(screen).WorkingArea;
            int x = screen.X;
            int y = screen.Y;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);
            shownAt = Environment.TickCount;
            Show();
            BringToFront();
            Activate();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;
                return cp;
            }
        }
    }
}
