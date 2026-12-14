using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MochiDesk
{
    public class HabitIntervalForm : Form
    {
        readonly HabitStore store;
        readonly string id;
        readonly Action<string> onChanged;
        readonly float k;
        readonly Label value;

        int P(int v) { return (int)Math.Round(v * k); }

        public HabitIntervalForm(HabitStore s, string habitId, Action<string> changed)
        {
            store = s;
            id = habitId;
            onChanged = changed;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;

            Habit h = store.Find(id);
            int cur = h == null ? 45 : h.IntervalMin;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            ClientSize = new Size(P(236), P(84));
            Font = new Font("Microsoft YaHei UI", 9f);

            var title = new Label();
            title.Text = (h == null ? "" : h.Label) + "间隔";
            title.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(52, 58, 70);
            title.AutoSize = true;
            title.Location = new Point(P(12), P(8));
            Controls.Add(title);

            value = new Label();
            value.Text = cur + " 分钟";
            value.Font = new Font("Microsoft YaHei UI", 9.5f);
            value.ForeColor = Color.FromArgb(83, 103, 232);
            value.TextAlign = ContentAlignment.MiddleRight;
            value.Size = new Size(P(80), P(20));
            value.Location = new Point(P(144), P(7));
            Controls.Add(value);

            var bar = new TrackBar();
            bar.Minimum = 5;
            bar.Maximum = 60;
            bar.TickFrequency = 5;
            bar.SmallChange = 1;
            bar.LargeChange = 5;
            bar.Value = Math.Max(5, Math.Min(60, cur));
            bar.TickStyle = TickStyle.None;
            bar.AutoSize = false;
            bar.Location = new Point(P(10), P(34));
            bar.Size = new Size(P(216), P(38));
            bar.BackColor = Color.White;
            bar.ValueChanged += delegate
            {
                value.Text = bar.Value + " 分钟";
                store.SetInterval(id, bar.Value);
                if (onChanged != null) onChanged(id);
            };
            Controls.Add(bar);

            using (var gp = RoundRect(new Rectangle(0, 0, Width, Height), P(12))) Region = new Region(gp);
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

        static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = Math.Max(2, rad * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(228, 231, 240), Math.Max(1f, k)))
            using (var gp = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), P(12)))
            {
                e.Graphics.DrawPath(pen, gp);
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Close();
        }

        public void ShowAt(Point screen)
        {
            var wa = Screen.FromPoint(screen).WorkingArea;
            int x = Math.Max(wa.Left + P(8), Math.Min(screen.X + P(8), wa.Right - Width - P(8)));
            int y = Math.Max(wa.Top + P(8), Math.Min(screen.Y + P(10), wa.Bottom - Height - P(8)));
            Location = new Point(x, y);
            Show();
            BringToFront();
            Activate();
        }
    }

    public class Habit
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public int IntervalMin { get; set; }
        public string LastDone { get; set; }
        public bool Reminded { get; set; }

        public DateTime? LastUtc()
        {
            DateTime d;
            if (!String.IsNullOrEmpty(LastDone) &&
                DateTime.TryParse(LastDone, null, System.Globalization.DateTimeStyles.RoundtripKind, out d))
            {
                return d.ToUniversalTime();
            }
            return null;
        }

        public DateTime? NextDue()
        {
            DateTime? last = LastUtc();
            if (last == null) return null;
            return last.Value.AddMinutes(IntervalMin);
        }

        public int RemainingSeconds(DateTime now)
        {
            DateTime? next = NextDue();
            if (next == null) return 0;
            return (int)Math.Ceiling((next.Value - now).TotalSeconds);
        }
    }

    public class HabitStore
    {
        public List<Habit> Items { get; set; }
        string path;
        readonly JavaScriptSerializer ser = new JavaScriptSerializer();

        public HabitStore(string file)
        {
            path = file;
            Items = new List<Habit>();
            try
            {
                if (File.Exists(path))
                {
                    var list = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as object[];
                    if (list != null)
                    {
                        foreach (object o in list)
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            var h = new Habit();
                            h.Id = d.ContainsKey("id") ? Convert.ToString(d["id"]) : "";
                            h.Label = d.ContainsKey("label") ? Convert.ToString(d["label"]) : "";
                            h.IntervalMin = d.ContainsKey("interval") ? Convert.ToInt32(d["interval"]) : 45;
                            h.LastDone = d.ContainsKey("last") ? Convert.ToString(d["last"]) : "";
                            h.Reminded = d.ContainsKey("reminded") && Convert.ToBoolean(d["reminded"]);
                            if (h.Id.Length > 0) Items.Add(h);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                PetData.Log("habits load: " + ex.Message);
            }
            Ensure("water", "喝水", 45);
            Ensure("rest", "休息", 60);
            Save();
        }

        void Ensure(string id, string label, int min)
        {
            if (Find(id) != null) return;
            var h = new Habit();
            h.Id = id;
            h.Label = label;
            h.IntervalMin = min;
            h.LastDone = DateTime.UtcNow.ToString("o");
            Items.Add(h);
        }

        public Habit Find(string id)
        {
            foreach (Habit h in Items) if (h.Id == id) return h;
            return null;
        }

        public void Save()
        {
            try
            {
                var arr = new List<Dictionary<string, object>>();
                foreach (Habit h in Items)
                {
                    var d = new Dictionary<string, object>();
                    d["id"] = h.Id;
                    d["label"] = h.Label;
                    d["interval"] = h.IntervalMin;
                    d["last"] = h.LastDone ?? "";
                    d["reminded"] = h.Reminded;
                    arr.Add(d);
                }
                File.WriteAllText(path, ser.Serialize(arr), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                PetData.Log("habits save: " + ex.Message);
            }
        }

        public Habit Tick(DateTime now)
        {
            foreach (Habit h in Items)
            {
                if (h.Reminded) continue;
                DateTime? next = h.NextDue();
                if (next != null && next.Value <= now)
                {
                    h.Reminded = true;
                    Save();
                    return h;
                }
            }
            return null;
        }

        public void Log(string id)
        {
            Habit h = Find(id);
            if (h == null) return;
            h.LastDone = DateTime.UtcNow.ToString("o");
            h.Reminded = false;
            Save();
        }

        public void SetInterval(string id, int minutes)
        {
            Habit h = Find(id);
            if (h == null) return;
            h.IntervalMin = Math.Max(5, Math.Min(240, minutes));
            h.Reminded = false;
            Save();
        }
    }
}
