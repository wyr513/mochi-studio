using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MochiDesk
{
    public class TodoItem
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }
        public int Minutes { get; set; }
        public string Due { get; set; }
        public int Remain { get; set; }
        public int RepeatMin { get; set; }
        public bool Reminded { get; set; }

        public DateTime? DueUtc()
        {
            DateTime d;
            if (!String.IsNullOrEmpty(Due) &&
                DateTime.TryParse(Due, null, System.Globalization.DateTimeStyles.RoundtripKind, out d))
            {
                return d.ToUniversalTime();
            }
            return null;
        }
        public bool Running()
        {
            return !Done && DueUtc() != null;
        }
    }

    public class TodoStore
    {
        public List<TodoItem> Items { get; set; }
        string path;
        readonly JavaScriptSerializer ser = new JavaScriptSerializer();

        public TodoStore(string file)
        {
            path = file;
            Items = new List<TodoItem>();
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
                            var it = new TodoItem();
                            it.Id = d.ContainsKey("id") ? Convert.ToString(d["id"]) : Guid.NewGuid().ToString("N");
                            it.Text = d.ContainsKey("text") ? Convert.ToString(d["text"]) : "";
                            it.Done = d.ContainsKey("done") && Convert.ToBoolean(d["done"]);
                            it.Minutes = d.ContainsKey("minutes") ? Convert.ToInt32(d["minutes"]) : 0;
                            it.Due = d.ContainsKey("due") ? Convert.ToString(d["due"]) : "";
                            it.Reminded = d.ContainsKey("reminded") && Convert.ToBoolean(d["reminded"]);
                            it.Remain = d.ContainsKey("remain") ? Convert.ToInt32(d["remain"]) : 0;
                            it.RepeatMin = d.ContainsKey("repeat") ? Convert.ToInt32(d["repeat"]) : 0;
                            if (!String.IsNullOrEmpty(it.Text)) Items.Add(it);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                PetData.Log("todos load: " + ex.Message);
            }
        }

        public void Save()
        {
            try
            {
                var arr = new List<Dictionary<string, object>>();
                foreach (TodoItem it in Items)
                {
                    var d = new Dictionary<string, object>();
                    d["id"] = it.Id;
                    d["text"] = it.Text;
                    d["done"] = it.Done;
                    d["minutes"] = it.Minutes;
                    d["due"] = it.Due ?? "";
                    d["remain"] = it.Remain;
                    d["repeat"] = it.RepeatMin;
                    d["reminded"] = it.Reminded;
                    arr.Add(d);
                }
                File.WriteAllText(path, ser.Serialize(arr), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                PetData.Log("todos save: " + ex.Message);
            }
        }

        public TodoItem Add(string text, int minutes)
        {
            var it = new TodoItem();
            it.Id = Guid.NewGuid().ToString("N");
            it.Text = text;
            it.Minutes = minutes;
            it.Due = "";
            it.Done = false;
            it.Reminded = false;
            Items.Insert(0, it);
            return it;
        }

        public TodoItem Find(string id)
        {
            foreach (TodoItem it in Items) if (it.Id == id) return it;
            return null;
        }

        public void Remove(string id)
        {
            TodoItem it = Find(id);
            if (it != null) Items.Remove(it);
        }

        public void SetDone(string id, bool done)
        {
            TodoItem it = Find(id);
            if (it == null) return;
            it.Done = done;
            if (done)
            {
                it.Due = "";
                it.Remain = 0;
                it.Reminded = false;
                if (it.RepeatMin > 0)
                {
                    it.Done = false;
                    it.Due = DateTime.UtcNow.AddMinutes(it.RepeatMin).ToString("o");
                }
            }
        }

        public void Start(string id)
        {
            TodoItem it = Find(id);
            if (it == null || it.Minutes <= 0 || it.Done) return;
            if (it.DueUtc() != null) return;
            if (it.Reminded || it.Remain <= 0) { it.Remain = it.Minutes * 60; it.Reminded = false; }
            it.Due = DateTime.UtcNow.AddSeconds(it.Remain).ToString("o");
            it.Remain = 0;
        }

        public void Stop(string id)
        {
            TodoItem it = Find(id);
            if (it == null) return;
            DateTime? due = it.DueUtc();
            if (due == null) return;
            double left = (due.Value - DateTime.UtcNow).TotalSeconds;
            it.Remain = left > 0 ? (int)Math.Ceiling(left) : 0;
            it.Due = "";
            it.Reminded = false;
        }

        public TodoItem Tick(DateTime utcNow)
        {
            foreach (TodoItem it in Items)
            {
                if (it.Done || it.Reminded) continue;
                DateTime? due = it.DueUtc();
                if (due != null && due.Value <= utcNow)
                {
                    if (it.RepeatMin > 0)
                    {
                        it.Reminded = false;
                        it.Due = utcNow.AddMinutes(it.RepeatMin).ToString("o");
                        it.Remain = 0;
                    }
                    else
                    {
                        it.Reminded = true;
                        it.Due = "";
                        it.Remain = 0;
                    }
                    Save();
                    return it;
                }
            }
            return null;
        }

        public void MoveTo(string id, int index)
        {
            TodoItem it = Find(id);
            if (it == null) return;
            Items.Remove(it);
            if (index < 0) index = 0;
            if (index > Items.Count) index = Items.Count;
            Items.Insert(index, it);
        }

        public int Remaining()
        {
            int n = 0;
            foreach (TodoItem it in Items) if (!it.Done) n++;
            return n;
        }
    }

    public class TodoPanel : Form
    {
        readonly TodoStore store;
        readonly PetForm pet;
        readonly float k = 1f;
        Panel listPanel;
        TextBox input;
        TrackBar slider;
        ComboBox repeat;
        Label durLabel;
        Label footer;
        Timer ticker;
        readonly Dictionary<string, Label> timeLabels = new Dictionary<string, Label>();
        readonly Dictionary<string, Label> habitLabels = new Dictionary<string, Label>();
        public HabitStore Habits;
        Panel dragRow;
        TodoItem dragItem;
        bool dragActive;
        int grabOffset, todoBaseY, todoRowH;
        int dropIndex = -1;
        public Action OnTalk;
        public Action OnChanged;

        int P(int v) { return (int)Math.Round(v * k); }
        int P(float v) { return (int)Math.Round(v * k); }

        public TodoPanel(TodoStore s, PetForm owner)
        {
            store = s;
            pet = owner;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            ClientSize = new Size(P(340), P(452));
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            KeyPreview = true;
            Text = "待办清单";

            BuildHeader();
            BuildInput();
            BuildList();
            BuildFooter();
            ApplyRegion();

            ticker = new Timer();
            ticker.Interval = 1000;
            ticker.Tick += delegate { UpdateTimes(); };
            ticker.Start();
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

        void ApplyRegion()
        {
            using (var p = RoundRect(new Rectangle(0, 0, Width, Height), P(14)))
            {
                Region = new Region(p);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(228, 231, 240), Math.Max(1f, k)))
            using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), P(14)))
            {
                e.Graphics.DrawPath(pen, p);
            }
        }

        void BuildHeader()
        {
            var title = new Label();
            title.Text = "待办清单";
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(38, 43, 54);
            title.AutoSize = true;
            title.Location = new Point(P(18), P(14));
            Controls.Add(title);

            var sub = new Label();
            sub.Text = "把鼠标放在小精灵身上 1 秒可以打开";
            sub.Font = new Font("Microsoft YaHei UI", 8f);
            sub.ForeColor = Color.FromArgb(150, 156, 168);
            sub.AutoSize = true;
            sub.Location = new Point(P(19), P(38));
            Controls.Add(sub);

            var talk = new Button();
            talk.Text = "对话";
            talk.Font = new Font("Microsoft YaHei UI", 8.5f);
            talk.Size = new Size(P(42), P(26));
            talk.Location = new Point(P(250), P(13));
            talk.FlatStyle = FlatStyle.Flat;
            talk.FlatAppearance.BorderSize = 1;
            talk.FlatAppearance.BorderColor = Color.FromArgb(220, 224, 234);
            talk.BackColor = Color.White;
            talk.ForeColor = Color.FromArgb(83, 103, 232);
            talk.Cursor = Cursors.Hand;
            talk.TabStop = false;
            talk.Click += delegate { if (OnTalk != null) OnTalk(); };
            Controls.Add(talk);

            var close = new Button();
            close.Text = "×";
            close.Font = new Font("Segoe UI Symbol", 11f);
            close.Size = new Size(P(28), P(28));
            close.Location = new Point(P(300), P(12));
            close.FlatStyle = FlatStyle.Flat;
            close.FlatAppearance.BorderSize = 0;
            close.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 245, 250);
            close.BackColor = Color.White;
            close.ForeColor = Color.FromArgb(140, 146, 158);
            close.Cursor = Cursors.Hand;
            close.TabStop = false;
            close.Click += delegate { Close(); };
            Controls.Add(close);
        }

        void BuildInput()
        {
            input = new TextBox();
            input.BorderStyle = BorderStyle.FixedSingle;
            input.Location = new Point(P(16), P(66));
            input.Size = new Size(P(156), P(28));
            input.Font = new Font("Microsoft YaHei UI", 9.5f);
            input.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTodo(); }
            };
            Controls.Add(input);

            var add = new Button();
            add.Text = "+";
            add.Font = new Font("Segoe UI Symbol", 12f, FontStyle.Bold);
            add.Size = new Size(P(36), P(28));
            add.Location = new Point(P(178), P(66));
            add.FlatStyle = FlatStyle.Flat;
            add.FlatAppearance.BorderSize = 0;
            add.FlatAppearance.MouseOverBackColor = Color.FromArgb(72, 90, 214);
            add.BackColor = Color.FromArgb(83, 103, 232);
            add.ForeColor = Color.White;
            add.Cursor = Cursors.Hand;
            add.TabStop = false;
            add.Click += delegate { AddTodo(); };
            Controls.Add(add);

            repeat = new ComboBox();
            repeat.DropDownStyle = ComboBoxStyle.DropDownList;
            repeat.Items.Add("不重复");
            repeat.Items.Add("每天");
            repeat.Items.Add("每 4 小时");
            repeat.Items.Add("每 2 小时");
            repeat.Items.Add("每 30 分钟");
            repeat.SelectedIndex = 0;
            repeat.Location = new Point(P(222), P(66));
            repeat.Size = new Size(P(100), P(28));
            repeat.FlatStyle = FlatStyle.Flat;
            repeat.Font = new Font("Microsoft YaHei UI", 8.5f);
            Controls.Add(repeat);

            slider = new TrackBar();
            slider.Minimum = 5;
            slider.Maximum = 60;
            slider.TickFrequency = 5;
            slider.SmallChange = 1;
            slider.LargeChange = 5;
            slider.Value = 25;
            slider.TickStyle = TickStyle.None;
            slider.AutoSize = false;
            slider.Location = new Point(P(16), P(100));
            slider.Size = new Size(P(214), P(34));
            slider.BackColor = Color.White;
            slider.ValueChanged += delegate { UpdateDurLabel(); };
            Controls.Add(slider);

            durLabel = new Label();
            durLabel.Text = "25 分钟";
            durLabel.Font = new Font("Microsoft YaHei UI", 9.5f);
            durLabel.ForeColor = Color.FromArgb(83, 103, 232);
            durLabel.TextAlign = ContentAlignment.MiddleRight;
            durLabel.Size = new Size(P(84), P(22));
            durLabel.Location = new Point(P(240), P(106));
            Controls.Add(durLabel);
        }

        void BuildList()
        {
            listPanel = new Panel();
            listPanel.Location = new Point(P(12), P(146));
            listPanel.Size = new Size(P(316), P(256));
            listPanel.AutoScroll = true;
            listPanel.BackColor = Color.White;
            Controls.Add(listPanel);
        }

        void BuildFooter()
        {
            footer = new Label();
            footer.AutoSize = false;
            footer.Size = new Size(P(200), P(20));
            footer.Location = new Point(P(18), P(414));
            footer.ForeColor = Color.FromArgb(150, 156, 168);
            footer.Font = new Font("Microsoft YaHei UI", 8.5f);
            Controls.Add(footer);

            var clear = new Button();
            clear.Text = "清除已完成";
            clear.Font = new Font("Microsoft YaHei UI", 8.5f);
            clear.Size = new Size(P(88), P(24));
            clear.Location = new Point(P(234), P(410));
            clear.FlatStyle = FlatStyle.Flat;
            clear.FlatAppearance.BorderSize = 0;
            clear.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 245, 250);
            clear.BackColor = Color.White;
            clear.ForeColor = Color.FromArgb(120, 127, 140);
            clear.Cursor = Cursors.Hand;
            clear.TabStop = false;
            clear.Click += delegate
            {
                for (int i = store.Items.Count - 1; i >= 0; i--)
                {
                    if (store.Items[i].Done) store.Items.RemoveAt(i);
                }
                store.Save();
                Reload();
            };
            Controls.Add(clear);
        }

        int RepeatValue()
        {
            switch (repeat.SelectedIndex)
            {
                case 1: return 1440;
                case 2: return 240;
                case 3: return 120;
                case 4: return 30;
                default: return 0;
            }
        }

        void UpdateDurLabel()
        {
            if (durLabel != null) durLabel.Text = slider.Value + " 分钟";
        }

        int MinuteValue()
        {
            return slider == null ? 25 : slider.Value;
        }

        void AddTodo()
        {
            string text = (input.Text ?? "").Trim();
            if (text.Length == 0) { input.Focus(); return; }
            if (text.Length > 60) text = text.Substring(0, 60);
            TodoItem added = store.Add(text, MinuteValue());
            added.RepeatMin = RepeatValue();
            store.Save();
            input.Clear();
            Reload();
            input.Focus();
        }

        public void Reload()
        {
            if (listPanel == null) return;
            int keepScroll = -listPanel.AutoScrollPosition.Y;
            listPanel.SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in listPanel.Controls) old.Add(c);
            listPanel.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            timeLabels.Clear();

            habitLabels.Clear();
            int rowH = P(58);
            int y = 0;
            if (Habits != null)
            {
                foreach (Habit h in Habits.Items)
                {
                    Panel hr = BuildHabitRow(h, y);
                    listPanel.Controls.Add(hr);
                    y += P(52);
                }
            }
            todoBaseY = y;
            todoRowH = rowH;
            foreach (TodoItem it in store.Items)
            {
                Panel row = BuildRow(it, y);
                listPanel.Controls.Add(row);
                y += rowH;
            }

            if (store.Items.Count == 0)
            {
                var empty = new Label();
                empty.Text = "还没有待办，先加一条吧";
                empty.ForeColor = Color.FromArgb(170, 176, 188);
                empty.AutoSize = true;
                empty.Location = new Point(P(12), P(16));
                listPanel.Controls.Add(empty);
            }

            listPanel.ResumeLayout();
            listPanel.AutoScrollPosition = new Point(0, Math.Max(0, keepScroll));
            footer.Text = "共 " + store.Items.Count + " 项 · 未完成 " + store.Remaining() + " 项";
            UpdateTimes();
        }

        Panel BuildHabitRow(Habit h, int top)
        {
            var row = new RoundedPanel();
            row.Radius = P(14);
            row.Fill = Color.FromArgb(239, 243, 253);
            row.Border = Color.Transparent;
            row.Location = new Point(0, top);
            row.Size = new Size(listPanel.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - P(8), P(46));
            Ui.DoubleBuffer(row);

            var name = new Label();
            name.Text = (h.Id == "water" ? "💧 " : "🪑 ") + h.Label;
            name.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            name.ForeColor = Color.FromArgb(62, 72, 96);
            name.AutoSize = false;
            name.Size = new Size(P(84), P(20));
            name.Location = new Point(P(14), P(13));
            name.BackColor = Color.Transparent;
            row.Controls.Add(name);

            var every = new Label();
            every.Text = h.IntervalMin + " 分/次 ▾";
            every.Font = new Font("Microsoft YaHei UI", 8f);
            every.ForeColor = Color.FromArgb(108, 118, 140);
            every.AutoSize = false;
            every.Size = new Size(P(74), P(18));
            every.Location = new Point(P(96), P(14));
            every.BackColor = Color.Transparent;
            every.Cursor = Cursors.Hand;
            var tip = new ToolTip();
            tip.SetToolTip(every, "点这里调整" + h.Label + "间隔（5~60 分钟）");
            every.Click += delegate
            {
                var f = new HabitIntervalForm(Habits, h.Id, delegate { Reload(); });
                f.ShowAt(Cursor.Position);
            };
            row.Controls.Add(every);

            var left = new Label();
            left.Text = HabitText(h);
            left.Font = new Font("Consolas", 9f);
            left.ForeColor = Color.FromArgb(83, 103, 232);
            left.TextAlign = ContentAlignment.MiddleRight;
            left.Size = new Size(P(54), P(20));
            left.Location = new Point(P(172), P(14));
            left.BackColor = Color.Transparent;
            row.Controls.Add(left);
            habitLabels[h.Id] = left;

            var mark = new RoundButton();
            mark.Text = "记一次";
            mark.Pill = false;
            mark.Size = new Size(P(62), P(28));
            mark.Location = new Point(P(228), P(9));
            mark.Font = new Font("Microsoft YaHei UI", 8f);
            mark.GlyphColor = Color.FromArgb(83, 103, 232);
            mark.Click += delegate
            {
                Habits.Log(h.Id);
                Habits.Save();
                Reload();
            };
            row.Controls.Add(mark);

            return row;
        }

        static string HabitText(Habit h)
        {
            DateTime? next = h.NextDue();
            if (next == null) return "—";
            int sec = (int)Math.Ceiling((next.Value - DateTime.UtcNow).TotalSeconds);
            if (sec <= 0) return "该" + h.Label + "了";
            return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
        }

        void LayoutSlots(Panel dragged, int target)
        {
            var others = new List<Panel>();
            foreach (Control c in listPanel.Controls)
            {
                var p = c as Panel;
                if (p == null || p == dragged) continue;
                if (p.Tag is TodoItem) others.Add(p);
            }
            others.Sort(delegate(Panel a, Panel b) { return a.Top.CompareTo(b.Top); });
            int slot = 0;
            foreach (Panel p in others)
            {
                if (slot == target) slot++;
                p.Top = todoBaseY + slot * todoRowH;
                slot++;
            }
        }

        int DropIndex(Panel dragged)
        {
            int center = dragged.Top + dragged.Height / 2;
            int idx = 0;
            foreach (Control c in listPanel.Controls)
            {
                var p = c as Panel;
                if (p == null || p == dragged) continue;
                if (!(p.Tag is TodoItem)) continue;
                if (p.Top + p.Height / 2 < center) idx++;
            }
            return idx;
        }

        Panel BuildRow(TodoItem it, int top)
        {
            var row = new RoundedPanel();
            row.Radius = P(14);
            row.Fill = Color.White;
            row.Location = new Point(0, top);
            row.Size = new Size(listPanel.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - P(8), P(52));
            row.Tag = it;
            row.Border = Color.FromArgb(235, 238, 246);
            Ui.DoubleBuffer(row);

            var check = new CheckBox();
            check.Checked = it.Done;
            check.Size = new Size(P(16), P(16));
            check.Location = new Point(P(12), P(19));
            check.Cursor = Cursors.Hand;
            check.BackColor = Color.Transparent;
            check.CheckedChanged += delegate
            {
                store.SetDone(it.Id, check.Checked);
                store.Save();
                Reload();
            };
            row.Controls.Add(check);

            var text = new Label();
            text.Text = it.Text;
            text.AutoEllipsis = true;
            text.Size = new Size(P(116), P(22));
            text.Location = new Point(P(36), P(16));
            text.ForeColor = it.Done ? Color.FromArgb(165, 171, 184) : Color.FromArgb(48, 54, 66);
            text.BackColor = Color.Transparent;
            if (it.Done) text.Font = new Font(text.Font, FontStyle.Strikeout);
            row.Controls.Add(text);

            var time = new Label();
            time.Text = TimeText(it);
            time.Size = new Size(P(50), P(20));
            time.Location = new Point(P(154), P(17));
            time.TextAlign = ContentAlignment.MiddleRight;
            time.ForeColor = TimeColor(it);
            time.Font = new Font("Consolas", 9f);
            time.BackColor = Color.Transparent;
            row.Controls.Add(time);
            timeLabels[it.Id] = time;

            bool running = it.DueUtc() != null && !it.Done;
            bool finished = it.Reminded && !it.Done && !running;

            var start = new RoundButton();
            start.Text = it.Done ? "–" : (running ? "⏸" : (finished ? "↻" : (it.Minutes > 0 ? "▶" : "–")));
            start.Enabled = it.Minutes > 0 && !it.Done;
            start.Pill = true;
            start.Size = new Size(P(32), P(30));
            start.Location = new Point(P(212), P(11));
            start.Font = new Font("Segoe UI Symbol", 9f);
            start.GlyphColor = running ? Color.FromArgb(233, 143, 166)
                              : (finished ? Color.FromArgb(190, 150, 90) : Color.FromArgb(83, 103, 232));
            start.Click += delegate
            {
                if (it.DueUtc() != null) store.Stop(it.Id);
                else store.Start(it.Id);
                store.Save();
                Reload();
            };
            row.Controls.Add(start);

            var del = new RoundButton();
            del.Text = "✕";
            del.Pill = true;
            del.Size = new Size(P(30), P(30));
            del.Location = new Point(P(250), P(11));
            del.Font = new Font("Segoe UI Symbol", 8.5f);
            del.GlyphColor = Color.FromArgb(172, 178, 190);
            del.Click += delegate
            {
                store.Remove(it.Id);
                store.Save();
                Reload();
            };
            row.Controls.Add(del);

            MouseEventHandler onDown = delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                dragRow = row;
                dragItem = it;
                int cy0 = listPanel.PointToClient(Cursor.Position).Y - listPanel.AutoScrollPosition.Y;
                grabOffset = cy0 - row.Top;
                dragActive = false;
                dropIndex = -1;
                row.Capture = true;
            };
            MouseEventHandler onMove = delegate(object s, MouseEventArgs e)
            {
                if (dragRow != row) return;
                int cy = listPanel.PointToClient(Cursor.Position).Y - listPanel.AutoScrollPosition.Y;
                if (!dragActive)
                {
                    if (Math.Abs(cy - (row.Top + grabOffset)) <= P(2)) return;
                    dragActive = true;
                    row.Fill = Color.FromArgb(232, 239, 255);
                    row.Border = Color.FromArgb(150, 172, 255);
                    row.Invalidate();
                }
                int ny = cy - grabOffset;
                if (ny < 0) ny = 0;
                row.Top = ny;
                int n = store.Items.Count;
                if (n > 0)
                {
                    int idx = (int)Math.Round((ny + row.Height / 2.0 - todoBaseY - todoRowH / 2.0) / todoRowH);
                    if (idx < 0) idx = 0;
                    if (idx > n - 1) idx = n - 1;
                    if (idx != dropIndex)
                    {
                        dropIndex = idx;
                        LayoutSlots(row, idx);
                    }
                }
            };
            MouseEventHandler onUp = delegate(object s, MouseEventArgs e)
            {
                if (dragRow != row) return;
                row.Capture = false;
                bool moved = dragActive;
                int idx = dropIndex;
                dragRow = null;
                dragActive = false;
                dropIndex = -1;
                row.Fill = Color.White;
                row.Border = Color.FromArgb(235, 238, 246);
                if (moved && idx >= 0)
                {
                    store.MoveTo(dragItem.Id, idx);
                    store.Save();
                    Reload();
                }
                else row.Invalidate();
            };
            row.MouseDown += onDown;
            row.MouseMove += onMove;
            row.MouseUp += onUp;
            text.MouseDown += onDown;
            text.MouseMove += onMove;
            text.MouseUp += onUp;
            time.MouseDown += onDown;
            time.MouseMove += onMove;
            time.MouseUp += onUp;
            row.Cursor = Cursors.SizeAll;
            text.Cursor = Cursors.SizeAll;

            return row;
        }

        static string TimeText(TodoItem it)
        {
            if (it.Done) return "已完成";
            DateTime? due = it.DueUtc();
            if (due != null)
            {
                TimeSpan left = due.Value - DateTime.UtcNow;
                if (left.TotalSeconds <= 0) return "时间到";
                int sec = (int)Math.Ceiling(left.TotalSeconds);
                return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
            }
            if (it.Remain > 0)
            {
                int sec = it.Remain;
                return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
            }
            if (it.Reminded) return "时间到";
            return it.Minutes > 0 ? (it.Minutes + ":00") : "—";
        }

        static Color TimeColor(TodoItem it)
        {
            if (it.Done) return Color.FromArgb(165, 171, 184);
            DateTime? due = it.DueUtc();
            if (due != null)
            {
                TimeSpan left = due.Value - DateTime.UtcNow;
                if (left.TotalSeconds <= 60) return Color.FromArgb(224, 106, 120);
                return Color.FromArgb(83, 103, 232);
            }
            if (it.Remain > 0) return Color.FromArgb(198, 150, 74);
            if (it.Reminded) return Color.FromArgb(224, 106, 120);
            return Color.FromArgb(150, 156, 168);
        }

        public void UpdateTimes()
        {
            if (Habits != null)
            {
                foreach (Habit h in Habits.Items)
                {
                    Label l;
                    if (habitLabels.TryGetValue(h.Id, out l)) l.Text = HabitText(h);
                }
            }
            foreach (TodoItem it in store.Items)
            {
                Label l;
                if (timeLabels.TryGetValue(it.Id, out l))
                {
                    l.Text = TimeText(it);
                    l.ForeColor = TimeColor(it);
                }
            }
        }

        public string DebugInfo()
        {
            string s = "panel " + ClientSize.Width + "x" + ClientSize.Height + " k=" + k;
            foreach (Control c in Controls)
            {
                s += " | " + c.GetType().Name + "@" + c.Left + "," + c.Top + " " + c.Width + "x" + c.Height;
            }
            return s;
        }

        public void ShowNear(Form petForm)
        {
            var screen = Screen.FromControl(petForm);
            Rectangle wa = screen.WorkingArea;
            int x = petForm.Left - Width - P(12);
            if (x < wa.Left + P(8)) x = petForm.Right + P(12);
            if (x + Width > wa.Right - P(8)) x = wa.Right - Width - P(8);
            int y = petForm.Top + P(40);
            if (y + Height > wa.Bottom - P(8)) y = wa.Bottom - Height - P(8);
            if (y < wa.Top + P(8)) y = wa.Top + P(8);
            Location = new Point(x, y);
            if (!Visible) Show();
            BringToFront();
            listPanel.PerformLayout();
            Invalidate(true);
            Update();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && ticker != null)
            {
                ticker.Stop();
                ticker.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
