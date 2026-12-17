using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace MochiDesk
{
    public class ScheduleWindow : Form
    {
        readonly ScheduleStore store;
        readonly float k = 1f;
        Panel grid;
        Label weekLabel;
        int viewWeek;
        DateTime now = DateTime.Now;
        readonly Color[] Palette = new Color[] {
            Color.FromArgb(91,124,250), Color.FromArgb(240,138,168), Color.FromArgb(87,184,148),
            Color.FromArgb(242,166,90), Color.FromArgb(155,123,240), Color.FromArgb(224,104,95),
            Color.FromArgb(63,169,214), Color.FromArgb(201,162,39), Color.FromArgb(127,140,255),
            Color.FromArgb(70,179,160)
        };

        int P(int v) { return (int)Math.Round(v * k); }
        int P(float v) { return (int)Math.Round(v * k); }

        const int LEFT_W = 42, TOP_H = 30, CELL_W = 84, CELL_H = 36;
        const int DAYS = 7, PERIODS = 12;

        public ScheduleWindow(ScheduleStore s)
        {
            store = s;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;
            viewWeek = store.CurrentWeek(DateTime.Now);

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            ClientSize = new Size(P(780), P(TOP_H + PERIODS * CELL_H + 84));
            Font = new Font("Microsoft YaHei UI", 9f);
            Text = "课表";

            BuildTop();
            BuildGrid();
            UpdateWeekLabel();
            MinimizeBox = false; MaximizeBox = false;

            var timer = new System.Windows.Forms.Timer();
            timer.Interval = 60000;
            timer.Tick += delegate { now = DateTime.Now; grid.Invalidate(); };
            timer.Start();
        }



        void BuildTop()
        {
            var prev = Round("◀", 224, 10, 30, 28);
            prev.Click += delegate { if (viewWeek > 1) { viewWeek--; UpdateWeekLabel(); } };
            Controls.Add(prev);

            weekLabel = new Label();
            weekLabel.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            weekLabel.ForeColor = Color.FromArgb(38, 43, 54);
            weekLabel.AutoSize = true;
            weekLabel.Location = new Point(P(258), P(13));
            Controls.Add(weekLabel);

            var next = Round("▶", 350, 10, 30, 28);
            next.Click += delegate { viewWeek++; UpdateWeekLabel(); };
            Controls.Add(next);

            var today = Round("本周", 386, 10, 44, 28);
            today.Click += delegate { viewWeek = store.CurrentWeek(DateTime.Now); UpdateWeekLabel(); };
            Controls.Add(today);

            var term = Round("学期设置", 436, 10, 64, 28);
            term.Click += delegate
            {
                using (var f = new TermForm(store)) { f.ShowDialog(this); }
                viewWeek = store.CurrentWeek(DateTime.Now); UpdateWeekLabel();
            };
            Controls.Add(term);

            var add = Round("＋ 添加课程", 506, 10, 84, 28);
            add.FlatAppearance.MouseOverBackColor = Color.Transparent;
            add.BackColor = Color.FromArgb(83, 103, 232);
            add.ForeColor = Color.White;
            add.FlatAppearance.BorderSize = 0;
            add.Click += delegate { AddCourse(1, 1); };
            Controls.Add(add);

            var imp = Round("导入课表", 596, 10, 70, 28);
            imp.Click += delegate { ImportDialog(); };
            Controls.Add(imp);

            var exp = Round("导出", 672, 10, 50, 28);
            exp.Click += delegate { ExportDialog(); };
            Controls.Add(exp);

            var close = Round("✕", 728, 10, 28, 28);
            close.Click += delegate { Close(); };
            Controls.Add(close);
        }

        Button Round(string text, int x, int y, int w, int h)
        {
            var b = new Button();
            b.Text = text;
            b.Font = new Font("Microsoft YaHei UI", 8.5f);
            b.Size = new Size(P(w), P(h));
            b.Location = new Point(P(x), P(y));
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(224, 228, 238);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 245, 252);
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(70, 78, 92);
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        void BuildGrid()
        {
            grid = new Panel();
            grid.Location = new Point(P(12), P(44));
            grid.Size = new Size(P(LEFT_W + DAYS * CELL_W), P(TOP_H + PERIODS * CELL_H));
            grid.BackColor = Color.White;
            Ui.DoubleBuffer(grid);
            grid.Paint += GridPaint;
            grid.MouseClick += GridClick;
            Controls.Add(grid);

            var hint = new Label();
            hint.Text = "点空白处添加课程 · 点课程块编辑/删除 · 今天是「" + ScheduleStore.DayName(ScheduleStore.ToDay(DateTime.Now.DayOfWeek)) + "」";
            hint.ForeColor = Color.FromArgb(150, 156, 168);
            hint.Font = new Font("Microsoft YaHei UI", 8f);
            hint.AutoSize = true;
            hint.Location = new Point(P(14), P(TOP_H + PERIODS * CELL_H + 56));
            Controls.Add(hint);
        }

        void UpdateWeekLabel()
        {
            if (string.IsNullOrEmpty(store.FirstWeekMonday)) return;
            int cur = store.CurrentWeek(DateTime.Now);
            weekLabel.Text = "第 " + viewWeek + " 周" + (viewWeek == cur ? "（本周）" : "");
            grid.Invalidate();
        }

        Rectangle CellRect(int day, int period)
        {
            return new Rectangle(P(LEFT_W + (day - 1) * CELL_W), P(TOP_H + (period - 1) * CELL_H), P(CELL_W), P(CELL_H));
        }

        void GridPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            int todayDay = ScheduleStore.ToDay(DateTime.Now.DayOfWeek);

            // header
            using (var hb = new SolidBrush(Color.FromArgb(245, 246, 250))) g.FillRectangle(hb, 0, 0, grid.Width, P(TOP_H));
            using (var f = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
            using (var tb = new SolidBrush(Color.FromArgb(110, 118, 132)))
            {
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                for (int d = 1; d <= DAYS; d++)
                {
                    var r = new Rectangle(P(LEFT_W + (d - 1) * CELL_W), 0, P(CELL_W), P(TOP_H));
                    if (d == todayDay) { using (var hb2 = new SolidBrush(Color.FromArgb(232, 236, 255))) g.FillRectangle(hb2, r); }
                    g.DrawString(ScheduleStore.DayName(d), f, d == todayDay ? Brushes.Black : tb, r, sf);
                }
                g.DrawString("节次", f, tb, new Rectangle(0, 0, P(LEFT_W), P(TOP_H)), sf);
            }

            // periods
            using (var f2 = new Font("Microsoft YaHei UI", 6.5f))
            using (var tb2 = new SolidBrush(Color.FromArgb(158, 164, 176)))
            using (var f3 = new Font("Microsoft YaHei UI", 8f, FontStyle.Bold))
            using (var tb3 = new SolidBrush(Color.FromArgb(78, 86, 101)))
            {
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                for (int p = 1; p <= PERIODS; p++)
                {
                    int top = P(TOP_H + (p - 1) * CELL_H);
                    g.DrawString(p.ToString(), f3, tb3, new Rectangle(0, top + P(1), P(LEFT_W), P(13)), sf);
                    var pt = ScheduleStore.Periods[p - 1];
                    g.DrawString(pt.Start, f2, tb2, new Rectangle(0, top + P(13), P(LEFT_W), P(10)), sf);
                    g.DrawString(pt.End, f2, tb2, new Rectangle(0, top + P(22), P(LEFT_W), P(10)), sf);
                }
            }

            // grid lines
            using (var pen = new Pen(Color.FromArgb(236, 239, 245), Math.Max(1f, k)))
            {
                for (int d = 0; d <= DAYS; d++)
                {
                    int x = P(LEFT_W + d * CELL_W);
                    g.DrawLine(pen, x, P(TOP_H), x, grid.Height);
                }
                for (int p = 0; p <= PERIODS; p++)
                {
                    int y = P(TOP_H + p * CELL_H);
                    g.DrawLine(pen, P(LEFT_W), y, grid.Width, y);
                }
            }

            // courses
            int week = viewWeek;
            foreach (Course c in store.CoursesOnForWeek(week))
            {
                var r = CellRect(c.Day, c.Start);
                r.Height = P(CELL_H * Math.Max(1, c.Span)) - P(3);
                r.Width -= P(4);
                r.X += P(2);
                r.Y += P(1);
                Color col = ParseColor(c.Color);
                using (var gp = Ui.Round(r, P(7)))
                {
                    using (var b = new SolidBrush(col)) g.FillPath(b, gp);
                    using (var pen = new Pen(Color.FromArgb(90, Color.White), P(2))) g.DrawPath(pen, gp);
                }
                var tr = new Rectangle(r.X + P(5), r.Y + P(3), r.Width - P(10), r.Height - P(6));
                using (var f4 = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
                using (var tb4 = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                    g.DrawString(c.Name, f4, tb4, tr, sf);
                    if (c.Span > 1)
                    {
                        using (var f5 = new Font("Microsoft YaHei UI", 7f))
                        {
                            string sub = (String.IsNullOrEmpty(c.Room) ? "" : c.Room) + (String.IsNullOrEmpty(c.Teacher) ? "" : (String.IsNullOrEmpty(c.Room) ? "" : " ") + c.Teacher);
                            if (sub.Length > 0) g.DrawString(sub, f5, tb4, new Rectangle(tr.X, tr.Y + P(19), tr.Width, tr.Height - P(20)), sf);
                        }
                    }
                }
            }

            // current time line
            if (viewWeek == store.CurrentWeek(now))
            {
                int minutes = now.Hour * 60 + now.Minute;
                for (int p = 0; p < PERIODS; p++)
                {
                    var pt = ScheduleStore.Periods[p];
                    int s = ParseMin(pt.Start), en = ParseMin(pt.End);
                    if (minutes >= s && minutes <= en)
                    {
                        float t = (float)(minutes - s) / Math.Max(1, en - s);
                        int y = P(TOP_H + p * CELL_H + (int)Math.Round(t * CELL_H));
                        using (var pen = new Pen(Color.FromArgb(224, 80, 80), Math.Max(2f, k * 1.5f)))
                            g.DrawLine(pen, P(LEFT_W), y, grid.Width, y);
                        break;
                    }
                }
            }
        }

        static int ParseMin(string hm)
        {
            string[] p = hm.Split(':');
            return Convert.ToInt32(p[0]) * 60 + Convert.ToInt32(p[1]);
        }

        static Color ParseColor(string hex)
        {
            try
            {
                if (!String.IsNullOrEmpty(hex) && hex.StartsWith("#") && hex.Length == 7)
                {
                    return Color.FromArgb(
                        Convert.ToInt32(hex.Substring(1, 2), 16),
                        Convert.ToInt32(hex.Substring(3, 2), 16),
                        Convert.ToInt32(hex.Substring(5, 2), 16));
                }
            }
            catch { }
            return Color.FromArgb(91, 124, 250);
        }

        void GridClick(object sender, MouseEventArgs e)
        {
            int day = (e.X - P(LEFT_W)) / P(CELL_W) + 1;
            int period = (e.Y - P(TOP_H)) / P(CELL_H) + 1;
            if (day < 1 || day > DAYS || period < 1 || period > PERIODS) return;

            foreach (Course c in store.CoursesOnForWeek(viewWeek))
            {
                if (c.Day == day && period >= c.Start && period < c.Start + c.Span)
                {
                    using (var f = new CourseForm(store, c)) { f.ShowDialog(this); }
                    UpdateWeekLabel();
                    return;
                }
            }
            AddCourse(day, period);
        }

        void AddCourse(int day, int period)
        {
            var c = new Course();
            c.Id = Guid.NewGuid().ToString("N");
            c.Name = "";
            c.Teacher = "";
            c.Room = "";
            c.Day = day;
            c.Start = period;
            c.Span = 2;
            c.WeekFrom = 1;
            c.WeekTo = store.TotalWeeks;
            c.Color = ScheduleStore.ColorFor(store.Courses.Count);
            using (var f = new CourseForm(store, c, true)) { f.ShowDialog(this); }
            UpdateWeekLabel();
        }

        void ImportDialog()
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = "导入课表（支持 JSON / CSV / TXT / ICS / 图片）";
                d.Filter = "课表文件 (*.json;*.csv;*.txt;*.ics;*.png;*.jpg;*.jpeg)|*.json;*.csv;*.txt;*.ics;*.png;*.jpg;*.jpeg|图片 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|所有文件 (*.*)|*.*";
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    string ext = Path.GetExtension(d.FileName).ToLower();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") { ImportImage(d.FileName); return; }
                    string r = store.Import(d.FileName);
                    MessageBox.Show(this, r, "导入课表", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    UpdateWeekLabel();
                    grid.Invalidate();
                }
            }
        }

        void ImportImage(string file)
        {
            if (!Ai.Ready())
            {
                MessageBox.Show(this, "识别图片需要在对话窗口右上角「AI」里填好 DeepSeek API Key（deepseek-flash 支持识图）。配置后再导入图片即可。", "导入图片", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Cursor = Cursors.WaitCursor;
            string today = DateTime.Now.ToString("yyyy-MM-dd") + "（周" + "日一二三四五六".Substring((int)DateTime.Now.DayOfWeek, 1) + "）";
            string prompt =
                "请识别这张课表截图，只输出 JSON，不要解释、不要代码块标记。格式：\n" +
                "{\"firstWeekMonday\":\"YYYY-MM-DD\",\"totalWeeks\":20,\"courses\":[{\"name\":\"高等数学\",\"teacher\":\"\",\"room\":\"教101\",\"day\":1,\"start\":1,\"span\":2,\"weekFrom\":1,\"weekTo\":16,\"parity\":0}]}\n" +
                "规则：day 1=周一 … 7=周日；start=开始节次，span=连续节数；parity 0=所有周、1=单周、2=双周（图上写「非本周」「单周」「双周」时据此判断）；" +
                "课程名、地点（如 @二教102）、老师尽量从字面提取；找不到的信息留空或给默认值（weekFrom=1，weekTo=totalWeeks，totalWeeks=20）。\n" +
                "节次时间基准：1 08:00-08:50，2 09:00-09:50，3 10:10-11:00，4 11:10-12:00，5 13:00-13:50，6 14:00-14:50，7 15:10-16:00，8 16:10-17:00，9 17:10-18:00，10 18:40-19:30，11 19:40-20:30，12 20:40-21:30。\n" +
                "今天是 " + today + "。如果图上有「第 N 周」和具体日期，请据此推算 firstWeekMonday（第一周的周一）。";

            var th = new System.Threading.Thread(delegate()
            {
                string err;
                string content = Ai.Vision("你是课表识别助手。", prompt, file, out err);
                string result;
                if (content == null) result = "识别失败：" + err;
                else
                {
                    int a = content.IndexOf('{'), b = content.LastIndexOf('}');
                    if (a < 0 || b <= a) result = "识别失败：模型没有返回 JSON";
                    else result = store.ImportJson(content.Substring(a, b - a + 1));
                }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        Cursor = Cursors.Default;
                        MessageBox.Show(this, result, "导入图片", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        UpdateWeekLabel();
                        grid.Invalidate();
                    });
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void ExportDialog()
        {
            using (var d = new SaveFileDialog())
            {
                d.Title = "导出课表";
                d.Filter = "课表 JSON (*.json)|*.json|日历 (*.ics)|*.ics";
                d.FileName = "mochi-timetable.json";
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (d.FileName.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)) File.WriteAllText(d.FileName, BuildIcs(), System.Text.Encoding.UTF8);
                    else File.WriteAllText(d.FileName, store.ExportJson(), System.Text.Encoding.UTF8);
                    MessageBox.Show(this, "已导出", "导出课表", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        string BuildIcs()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("BEGIN:VCALENDAR");
            sb.AppendLine("VERSION:2.0");
            sb.AppendLine("PRODID:-//Mochi Studio//Timetable//CN");
            int week = store.CurrentWeek(DateTime.Now);
            DateTime first = store.FirstMonday();
            foreach (Course c in store.Courses)
            {
                DateTime d = first.AddDays((c.WeekFrom - 1) * 7 + (c.Day - 1));
                DateTime st = ScheduleStore.PeriodStart(c.Start, d);
                DateTime en = ScheduleStore.PeriodEnd(c.Start + c.Span - 1, d);
                sb.AppendLine("BEGIN:VEVENT");
                sb.AppendLine("SUMMARY:" + c.Name);
                if (c.Room.Length > 0) sb.AppendLine("LOCATION:" + c.Room);
                sb.AppendLine("DTSTART:" + st.ToString("yyyyMMdd'T'HHmmss"));
                sb.AppendLine("DTEND:" + en.ToString("yyyyMMdd'T'HHmmss"));
                sb.AppendLine("RRULE:FREQ=WEEKLY;COUNT=" + Math.Max(1, c.WeekTo - c.WeekFrom + 1));
                sb.AppendLine("END:VEVENT");
            }
            sb.AppendLine("END:VCALENDAR");
            return sb.ToString();
        }

        public void ShowNear(Form pet)
        {
            var wa = Screen.FromControl(pet).WorkingArea;
            int x = pet.Left - Width - P(12);
            if (x < wa.Left + P(8)) x = pet.Right + P(12);
            if (x + Width > wa.Right - P(8)) x = wa.Right - Width - P(8);
            int y = pet.Top;
            if (y + Height > wa.Bottom - P(8)) y = wa.Bottom - Height - P(8);
            if (y < wa.Top + P(8)) y = wa.Top + P(8);
            Location = new Point(x, y);
            if (!Visible) Show();
            BringToFront();
        }
    }

    public class TermForm : Form
    {
        readonly ScheduleStore store;
        readonly float k = 1f;
        DateTimePicker date;
        NumericUpDown weeks;
        int P(int v) { return (int)Math.Round(v * k); }

        public TermForm(ScheduleStore s)
        {
            store = s;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = "学期设置";
            ClientSize = new Size(P(320), P(150));

            var l1 = new Label(); l1.Text = "开学第一周的周一："; l1.AutoSize = true; l1.Location = new Point(P(16), P(18)); Controls.Add(l1);
            date = new DateTimePicker();
            date.Format = DateTimePickerFormat.Short;
            date.Location = new Point(P(170), P(14));
            date.Size = new Size(P(130), P(26));
            DateTime first;
            if (!DateTime.TryParse(store.FirstWeekMonday, out first)) first = DateTime.Today;
            date.Value = first;
            Controls.Add(date);

            var l2 = new Label(); l2.Text = "总周数："; l2.AutoSize = true; l2.Location = new Point(P(16), P(60)); Controls.Add(l2);
            weeks = new NumericUpDown();
            weeks.Minimum = 1; weeks.Maximum = 30; weeks.Value = Math.Max(1, Math.Min(30, store.TotalWeeks));
            weeks.Location = new Point(P(170), P(56));
            weeks.Size = new Size(P(80), P(26));
            Controls.Add(weeks);

            var ok = new Button(); ok.Text = "保存"; ok.Location = new Point(P(226), P(106)); ok.Size = new Size(P(76), P(30));
            ok.Click += delegate
            {
                store.FirstWeekMonday = date.Value.Date.ToString("yyyy-MM-dd");
                store.TotalWeeks = (int)weeks.Value;
                store.Save();
                Close();
            };
            Controls.Add(ok);
        }
    }

    public class CourseForm : Form
    {
        readonly ScheduleStore store;
        readonly Course course;
        readonly bool isNew;
        readonly float k = 1f;
        TextBox name, teacher, room;
        ComboBox day, start, span, wf, wt, parity;
        string chosenColor;
        int P(int v) { return (int)Math.Round(v * k); }

        public CourseForm(ScheduleStore s, Course c) : this(s, c, false) { }

        public CourseForm(ScheduleStore s, Course c, bool isNew)
        {
            store = s;
            course = c;
            this.isNew = isNew;
            chosenColor = c.Color;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = isNew ? "添加课程" : "编辑课程";
            ClientSize = new Size(P(360), P(450));

            AddLabel("课程名", 16, 16); name = AddBox(c.Name, 16, 36);
            AddLabel("老师", 16, 74); teacher = AddBox(c.Teacher, 16, 94);
            AddLabel("地点", 16, 132); room = AddBox(c.Room, 16, 152);

            AddLabel("星期", 16, 190);
            day = AddCombo(16, 210, 90);
            for (int i = 1; i <= 7; i++) day.Items.Add(ScheduleStore.DayName(i));
            day.SelectedIndex = Math.Max(0, Math.Min(6, c.Day - 1));

            AddLabel("开始节", 120, 190);
            start = AddCombo(120, 210, 80);
            for (int i = 1; i <= 12; i++) start.Items.Add(i + " 节");
            start.SelectedIndex = Math.Max(0, Math.Min(11, c.Start - 1));

            AddLabel("节数", 214, 190);
            span = AddCombo(214, 210, 70);
            for (int i = 1; i <= 6; i++) span.Items.Add(i + " 节");
            span.SelectedIndex = Math.Max(0, Math.Min(5, c.Span - 1));

            AddLabel("周次", 214, 250);
            parity = AddCombo(214, 270, 90);
            parity.Items.Add("所有周");
            parity.Items.Add("单周");
            parity.Items.Add("双周");
            parity.SelectedIndex = Math.Max(0, Math.Min(2, c.Parity));

            AddLabel("开始周", 16, 250);
            wf = AddCombo(16, 270, 90);
            for (int i = 1; i <= Math.Max(1, store.TotalWeeks); i++) wf.Items.Add("第 " + i + " 周");
            wf.SelectedIndex = Math.Max(0, Math.Min(wf.Items.Count - 1, c.WeekFrom - 1));

            AddLabel("结束周", 120, 250);
            wt = AddCombo(120, 270, 90);
            for (int i = 1; i <= Math.Max(1, store.TotalWeeks); i++) wt.Items.Add("第 " + i + " 周");
            wt.SelectedIndex = Math.Max(0, Math.Min(wt.Items.Count - 1, c.WeekTo - 1));

            AddLabel("颜色", 16, 310);
            int ci = 0;
            foreach (string hex in ScheduleStore.Palette)
            {
                string col = hex;
                var sw = new Button();
                sw.Size = new Size(P(26), P(26));
                sw.Location = new Point(P(60 + ci * 30), P(306));
                sw.FlatStyle = FlatStyle.Flat;
                sw.FlatAppearance.BorderSize = 1;
                sw.FlatAppearance.BorderColor = String.Equals(chosenColor, col) ? Color.FromArgb(60, 70, 120) : Color.White;
                sw.BackColor = ParseHex(col);
                sw.Cursor = Cursors.Hand;
                sw.TabStop = false;
                sw.Click += delegate
                {
                    chosenColor = col;
                    foreach (Control ctl in Controls) { var bb = ctl as Button; if (bb != null && bb.Size.Width == P(26)) { bb.FlatAppearance.BorderColor = Color.White; } }
                    sw.FlatAppearance.BorderColor = Color.FromArgb(60, 70, 120);
                    sw.Invalidate();
                };
                Controls.Add(sw);
                ci++;
            }

            var save = new Button(); save.Text = "保存"; save.Location = new Point(P(246), P(390)); save.Size = new Size(P(84), P(32));
            save.Click += delegate
            {
                course.Name = name.Text.Trim();
                if (course.Name.Length == 0) { MessageBox.Show(this, "请填写课程名"); return; }
                course.Teacher = teacher.Text.Trim();
                course.Room = room.Text.Trim();
                course.Day = day.SelectedIndex + 1;
                course.Start = start.SelectedIndex + 1;
                course.Span = span.SelectedIndex + 1;
                course.WeekFrom = wf.SelectedIndex + 1;
                course.WeekTo = Math.Max(course.WeekFrom, wt.SelectedIndex + 1);
                course.Parity = parity.SelectedIndex;
                course.Color = chosenColor;
                if (isNew) store.Courses.Add(course);
                store.Save();
                Close();
            };
            Controls.Add(save);

            var cancel = new Button(); cancel.Text = "取消"; cancel.Location = new Point(P(150), P(390)); cancel.Size = new Size(P(84), P(32));
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);

            if (!isNew)
            {
                var del = new Button(); del.Text = "删除"; del.Location = new Point(P(54), P(390)); del.Size = new Size(P(84), P(32));
                del.ForeColor = Color.FromArgb(200, 70, 70);
                del.Click += delegate
                {
                    if (MessageBox.Show(this, "删除这门课？", "删除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        store.Courses.Remove(course);
                        store.Save();
                        Close();
                    }
                };
                Controls.Add(del);
            }
        }

        void AddLabel(string text, int x, int y)
        {
            var l = new Label(); l.Text = text; l.AutoSize = true; l.Font = new Font("Microsoft YaHei UI", 8.5f);
            l.ForeColor = Color.FromArgb(110, 118, 132); l.Location = new Point(P(x), P(y)); Controls.Add(l);
        }

        static Color ParseHex(string hex)
        {
            try
            {
                if (!String.IsNullOrEmpty(hex) && hex.StartsWith("#") && hex.Length == 7)
                    return Color.FromArgb(Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16), Convert.ToInt32(hex.Substring(5, 2), 16));
            }
            catch { }
            return Color.FromArgb(91, 124, 250);
        }

        TextBox AddBox(string value, int x, int y)
        {
            var b = new TextBox();
            b.Text = value ?? "";
            b.Location = new Point(P(x), P(y));
            b.Size = new Size(P(328), P(28));
            b.Font = new Font("Microsoft YaHei UI", 9.5f);
            Controls.Add(b);
            return b;
        }

        ComboBox AddCombo(int x, int y, int w)
        {
            var c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Location = new Point(P(x), P(y));
            c.Size = new Size(P(w), P(28));
            Controls.Add(c);
            return c;
        }
    }
}
