using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace MochiDesk
{
    public static class SpeechIn
    {
        static object engine;
        static Type engType;
        static bool tried;
        public static string Error = "";

        public static bool Ensure()
        {
            if (tried) return engine != null;
            tried = true;
            try
            {
                engType = Type.GetType("System.Speech.Recognition.SpeechRecognitionEngine, System.Speech");
                if (engType == null) { Error = "系统没有语音组件"; return false; }
                engine = Activator.CreateInstance(engType);
                engType.GetMethod("SetInputToDefaultAudioDevice").Invoke(engine, null);
                Type dg = Type.GetType("System.Speech.Recognition.DictationGrammar, System.Speech");
                object g = Activator.CreateInstance(dg);
                engType.GetMethod("LoadGrammar").Invoke(engine, new object[] { g });
                return true;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                engine = null;
                return false;
            }
        }

        public static string Listen(int seconds)
        {
            if (!Ensure()) return "";
            try
            {
                var m = engType.GetMethod("Recognize", new Type[] { typeof(TimeSpan) });
                object res = m.Invoke(engine, new object[] { TimeSpan.FromSeconds(seconds) });
                if (res == null) return "";
                var p = res.GetType().GetProperty("Text");
                return p == null ? "" : Convert.ToString(p.GetValue(res, null));
            }
            catch
            {
                return "";
            }
        }
    }

    public class TalkResult
    {
        public string Reply;
        public bool Changed;
    }

    public static class Intents
    {
        static string Clean(string s)
        {
            return (s ?? "").Trim().Trim('。', '，', ',', '.', '！', '!', '？', '?', '～', '~', '、', ' ');
        }

        static string AfterPrefix(string t, string prefix)
        {
            int i = t.IndexOf(prefix);
            if (i < 0) return null;
            string rest = Clean(t.Substring(i + prefix.Length));
            rest = rest.Replace("现在", "").Replace("一下", "").Replace("接着", "").Trim();
            rest = rest.TrimEnd('了', '啦', '呀', '哦', '呢', '吧', ' ', '。', '，', ',', '.', '！', '!', '～', '~');
            if (rest == "了") rest = "";
            return rest;
        }

        static TodoItem Match(TodoStore todos, string kw)
        {
            if (String.IsNullOrEmpty(kw)) return null;
            TodoItem best = null;
            foreach (TodoItem it in todos.Items)
            {
                if (it.Text == null) continue;
                if (it.Text.Contains(kw) || kw.Contains(it.Text)) { best = it; break; }
            }
            if (best == null) return null;
            return best;
        }

        static string Fmt(DateTime utc)
        {
            return utc.ToLocalTime().ToString("HH:mm");
        }

        static string TimeLeft(TodoItem it)
        {
            DateTime? due = it.DueUtc();
            if (due != null)
            {
                int sec = (int)Math.Ceiling((due.Value - DateTime.UtcNow).TotalSeconds);
                if (sec < 0) sec = 0;
                return (sec / 60).ToString("00") + ":" + (sec % 60).ToString("00");
            }
            if (it.Remain > 0)
            {
                return (it.Remain / 60).ToString("00") + ":" + (it.Remain % 60).ToString("00");
            }
            return it.Minutes + ":00";
        }

        public static TalkResult Handle(string raw, TodoStore todos, HabitStore habits)
        {
            var r = new TalkResult();
            string t = Clean(raw);
            if (t.Length == 0) { r.Reply = "我在听～"; return r; }
            var parts = new List<string>();

            bool isReminder = (t.Contains("提醒") && t.Contains("分钟")) || t.Contains("加一个") || t.Contains("添加");
            bool drank = !isReminder && (t.Contains("喝水") || t.Contains("喝了水") || t.Contains("一杯水") || t.Contains("补水") || t.Contains("饮水") || t.Contains("倒水"));
            bool rested = !isReminder && (t.Contains("厕所") || t.Contains("休息") || t.Contains("站起来") || t.Contains("走动") || t.Contains("活动") || t.Contains("放松") || t.Contains("伸懒腰"));

            if (drank)
            {
                habits.Log("water");
                Habit h = habits.Find("water");
                parts.Add("补水成功，下次 " + Fmt(h.NextDue().Value) + " 提醒你喝水");
                r.Changed = true;
            }
            if (rested)
            {
                habits.Log("rest");
                Habit h = habits.Find("rest");
                parts.Add("休息记下了，下次 " + Fmt(h.NextDue().Value) + " 提醒你休息");
                r.Changed = true;
            }

            bool handledTask = false;

            if (t.Contains("完成") || t.Contains("做完") || t.Contains("搞定") || t.Contains("写完"))
            {
                string kw = AfterPrefix(t, "完成");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "做完");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "写完");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "搞定");
                if (String.IsNullOrEmpty(kw))
                {
                    int cut2 = t.IndexOf("做完");
                    if (cut2 < 0) cut2 = t.IndexOf("写完");
                    if (cut2 < 0) cut2 = t.IndexOf("完成");
                    if (cut2 > 0) kw = Clean(t.Substring(0, cut2));
                }
                TodoItem it = Match(todos, kw);
                if (it == null && String.IsNullOrEmpty(kw))
                {
                    foreach (TodoItem x in todos.Items) if (!x.Done) { it = x; break; }
                }
                if (it != null)
                {
                    todos.SetDone(it.Id, true);
                    todos.Save();
                    r.Changed = true;
                    handledTask = true;
                    if (it.RepeatMin > 0)
                        parts.Add("「" + it.Text + "」完成啦，下次 " + Fmt(DateTime.UtcNow.AddMinutes(it.RepeatMin)) + " 再提醒你");
                    else
                        parts.Add("「" + it.Text + "」完成啦，辛苦");
                }
            }
            else if (t.Contains("继续") || t.Contains("接着") || t.Contains("开始写") || t.Contains("开始做"))
            {
                string kw = AfterPrefix(t, "继续写作");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "继续写");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "继续");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "接着");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "开始写");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "开始做");
                TodoItem it = Match(todos, kw);
                if (it == null && String.IsNullOrEmpty(kw))
                {
                    foreach (TodoItem x in todos.Items) if (!x.Done) { it = x; break; }
                }
                if (it != null)
                {
                    if (!it.Done) todos.Start(it.Id);
                    todos.Save();
                    r.Changed = true;
                    handledTask = true;
                    parts.Add("继续「" + it.Text + "」，还剩 " + TimeLeft(it));
                }
            }
            else if (t.Contains("提醒我") || t.Contains("加一个") || t.Contains("添加") || t.Contains("记一下"))
            {
                int mins = 25;
                Match m = Regex.Match(t, "(\\d+)\\s*分钟");
                if (m.Success) mins = Math.Max(1, Math.Min(600, Convert.ToInt32(m.Groups[1].Value)));
                string title = t;
                int cut = title.IndexOf("提醒我");
                if (cut >= 0) title = title.Substring(cut + 3);
                title = Regex.Replace(title, "\\d+\\s*分钟(后)?", "").Trim(' ', '，', ',', '。', '.', '后');
                if (title.Length == 0) title = "待办";
                TodoItem it = todos.Add(title, mins);
                todos.Start(it.Id);
                todos.Save();
                r.Changed = true;
                handledTask = true;
                parts.Add(mins + " 分钟后提醒你「" + title + "」");
            }

            if (parts.Count == 0 && (t.Contains("进度") || t.Contains("待办") || t.Contains("还有什么") || t.Contains("接下来")))
            {
                var open = new List<TodoItem>();
                foreach (TodoItem x in todos.Items) if (!x.Done) open.Add(x);
                if (open.Count == 0) parts.Add("待办都清空啦，休息一下");
                else
                {
                    string s = "还有 " + open.Count + " 项：";
                    for (int i = 0; i < open.Count && i < 3; i++) s += (i > 0 ? "、" : "") + "「" + open[i].Text + "」";
                    parts.Add(s);
                }
            }

            if (parts.Count == 0)
                r.Reply = "我在听～ 可以跟我说「我喝了一杯水」「休息一下」「继续写作」「完成写作」";
            else
                r.Reply = String.Join("；", parts.ToArray());

            if (!handledTask && parts.Count > 0 && (drank || rested)) r.Changed = true;
            return r;
        }
    }

    public class TalkWindow : Form
    {
        readonly TodoStore todos;
        readonly HabitStore habits;
        readonly Action<string> onReply;
        readonly Action onChanged;
        readonly float k = 1f;
        TextBox log;
        TextBox input;
        Button mic;

        int P(int v) { return (int)Math.Round(v * k); }
        int P(float v) { return (int)Math.Round(v * k); }

        public TalkWindow(TodoStore t, HabitStore h, Action<string> reply, Action changed)
        {
            todos = t;
            habits = h;
            onReply = reply;
            onChanged = changed;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            ClientSize = new Size(P(340), P(268));
            Font = new Font("Microsoft YaHei UI", 9.5f);
            KeyPreview = true;
            Text = "和小精灵说话";

            var title = new Label();
            title.Text = "和小精灵说说话";
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(38, 43, 54);
            title.AutoSize = true;
            title.Location = new Point(P(18), P(14));
            Controls.Add(title);

            var close = new Button();
            close.Text = "×";
            close.Font = new Font("Segoe UI Symbol", 11f);
            close.Size = new Size(P(28), P(28));
            close.Location = new Point(P(298), P(12));
            close.FlatStyle = FlatStyle.Flat;
            close.FlatAppearance.BorderSize = 0;
            close.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 245, 250);
            close.BackColor = Color.White;
            close.ForeColor = Color.FromArgb(140, 146, 158);
            close.Cursor = Cursors.Hand;
            close.TabStop = false;
            close.Click += delegate { Close(); };
            Controls.Add(close);

            log = new TextBox();
            log.Multiline = true;
            log.ReadOnly = true;
            log.ScrollBars = ScrollBars.Vertical;
            log.BorderStyle = BorderStyle.None;
            log.BackColor = Color.FromArgb(248, 249, 252);
            log.ForeColor = Color.FromArgb(70, 78, 92);
            log.Font = new Font("Microsoft YaHei UI", 9f);
            log.Location = new Point(P(16), P(46));
            log.Size = new Size(P(308), P(118));
            Controls.Add(log);

            input = new TextBox();
            input.BorderStyle = BorderStyle.FixedSingle;
            input.Location = new Point(P(16), P(174));
            input.Size = new Size(P(240), P(28));
            input.Font = new Font("Microsoft YaHei UI", 9.5f);
            input.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Send(); }
            };
            Controls.Add(input);

            var send = new Button();
            send.Text = "发送";
            send.Size = new Size(P(62), P(28));
            send.Location = new Point(P(262), P(174));
            send.FlatStyle = FlatStyle.Flat;
            send.FlatAppearance.BorderSize = 0;
            send.BackColor = Color.FromArgb(83, 103, 232);
            send.ForeColor = Color.White;
            send.Cursor = Cursors.Hand;
            send.TabStop = false;
            send.Click += delegate { Send(); };
            Controls.Add(send);

            mic = new Button();
            mic.Text = "按住说话（点一下，说 5 秒）";
            mic.Size = new Size(P(308), P(28));
            mic.Location = new Point(P(16), P(210));
            mic.FlatStyle = FlatStyle.Flat;
            mic.FlatAppearance.BorderSize = 1;
            mic.FlatAppearance.BorderColor = Color.FromArgb(220, 224, 234);
            mic.BackColor = Color.White;
            mic.ForeColor = Color.FromArgb(90, 98, 112);
            mic.Cursor = Cursors.Hand;
            mic.TabStop = false;
            mic.Click += delegate { Listen(); };
            Controls.Add(mic);

            log.AppendText("小精灵：把想做的事告诉我吧，比如「我喝了一杯水，现在继续写作」。\r\n");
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyRegion();
            Invalidate(true);
            Update();
            input.Focus();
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

        void Send()
        {
            string text = (input.Text ?? "").Trim();
            if (text.Length == 0) return;
            input.Clear();
            log.AppendText("你：" + text + "\r\n");
            TalkResult r = Intents.Handle(text, todos, habits);
            log.AppendText("小精灵：" + r.Reply + "\r\n");
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
            if (onReply != null) onReply(r.Reply);
            if (r.Changed && onChanged != null) onChanged();
        }

        void Listen()
        {
            if (!SpeechIn.Ensure())
            {
                log.AppendText("小精灵：这台电脑的语音识别不可用（" + SpeechIn.Error + "），先用打字吧～\r\n");
                return;
            }
            mic.Enabled = false;
            mic.Text = "正在听…（5 秒）";
            string heard = "";
            var th = new Thread(delegate()
            {
                heard = SpeechIn.Listen(5);
            });
            th.IsBackground = true;
            th.Start();
            var timer = new System.Windows.Forms.Timer();
            timer.Interval = 300;
            timer.Tick += delegate
            {
                if (th.IsAlive) return;
                timer.Stop();
                timer.Dispose();
                mic.Enabled = true;
                mic.Text = "按住说话（点一下，说 5 秒）";
                if (String.IsNullOrEmpty(heard))
                {
                    log.AppendText("小精灵：没听清，再说一次？\r\n");
                    return;
                }
                input.Text = heard;
                Send();
            };
            timer.Start();
        }

        public void ShowNear(Form pet)
        {
            var screen = Screen.FromControl(pet);
            Rectangle wa = screen.WorkingArea;
            int x = pet.Left - Width - P(12);
            if (x < wa.Left + P(8)) x = pet.Right + P(12);
            if (x + Width > wa.Right - P(8)) x = wa.Right - Width - P(8);
            int y = pet.Top + P(40);
            if (y + Height > wa.Bottom - P(8)) y = wa.Bottom - Height - P(8);
            if (y < wa.Top + P(8)) y = wa.Top + P(8);
            Location = new Point(x, y);
            if (!Visible) Show();
            BringToFront();
            Activate();
            input.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }
    }
}
