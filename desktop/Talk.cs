using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Text;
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

        static int Num(string s)
        {
            if (s == null) return 0;
            s = s.Trim();
            int v;
            if (int.TryParse(s, out v)) return v;
            if (s == "半") return 0;
            string digits = "零一二三四五六七八九";
            int ten = s.IndexOf('十');
            if (ten >= 0)
            {
                int a = ten == 0 ? 1 : digits.IndexOf(s[0]);
                int b = ten == s.Length - 1 ? 0 : digits.IndexOf(s[ten + 1]);
                if (a < 0) a = 1;
                if (b < 0) b = 0;
                return a * 10 + b;
            }
            if (s == "两") return 2;
            int d = digits.IndexOf(s[0]);
            return d < 0 ? 0 : d;
        }

        static int ParseRepeat(string t)
        {
            if (t.Contains("每天") || t.Contains("每日") || t.Contains("天天") || t.Contains("工作日")) return 1440;
            if (t.Contains("每周") || t.Contains("每星期")) return 10080;
            if (t.Contains("每小时")) return 60;
            Match m = Regex.Match(t, "每\\s*([0-9一二两三四五六七八九十]+)\\s*个?小时");
            if (m.Success) return Math.Max(1, Num(m.Groups[1].Value)) * 60;
            m = Regex.Match(t, "每\\s*([0-9一二两三四五六七八九十]+)\\s*分钟");
            if (m.Success) return Math.Max(1, Num(m.Groups[1].Value));
            return 0;
        }

        static string DayWord(string t)
        {
            if (t.Contains("后天")) return "后天";
            if (t.Contains("明")) return "明天";
            if (t.Contains("今天") || t.Contains("今晚") || t.Contains("今早")) return "今天";
            return "";
        }

        static bool TryParseWhen(string t, out DateTime when, out bool hasTime)
        {
            when = DateTime.MinValue;
            hasTime = false;
            DateTime now = DateTime.Now;

            Match m = Regex.Match(t, "([0-9一二两三四五六七八九十]+)\\s*个?小时(后|以后|之后)?");
            if (m.Success && (m.Value.Contains("后") || m.Value.Contains("以后") || m.Value.Contains("之后")))
            {
                when = now.AddHours(Num(m.Groups[1].Value));
                hasTime = true;
                return true;
            }
            m = Regex.Match(t, "([0-9一二两三四五六七八九十]+)\\s*分钟(后|以后|之后)");
            if (m.Success)
            {
                when = now.AddMinutes(Num(m.Groups[1].Value));
                hasTime = true;
                return true;
            }

            // 先确定日期（周X / 今天 / 明天 / 后天 / 下周X）
            DateTime baseDate = now.Date;
            bool daySpecified = false;
            Match w = Regex.Match(t, "(下个?)?(周|星期)([一二三四五六日天])");
            if (w.Success)
            {
                int dow = "日一二三四五六".IndexOf(w.Groups[3].Value == "天" ? "日" : w.Groups[3].Value);
                if (dow >= 0)
                {
                    int diff = (dow - (int)now.DayOfWeek + 7) % 7;
                    if (diff == 0) diff = 7;
                    baseDate = now.Date.AddDays(diff);
                    if (w.Groups[1].Value.Length > 0) baseDate = baseDate.AddDays(7);
                    daySpecified = true;
                }
            }
            else if (t.Contains("明天") || t.Contains("明早") || t.Contains("明晚"))
            {
                baseDate = now.Date.AddDays(1);
                daySpecified = true;
            }
            else if (t.Contains("后天")) { baseDate = now.Date.AddDays(2); daySpecified = true; }
            else if (t.Contains("今天") || t.Contains("今晚") || t.Contains("今早")) { daySpecified = true; }

            // 再解析几点
            m = Regex.Match(t, "([0-9一二两三四五六七八九十]{1,2})\\s*[点時时:：]\\s*([0-9]{1,2}|半)?");
            if (m.Success)
            {
                int hh = Num(m.Groups[1].Value);
                if (hh >= 0 && hh <= 23)
                {
                    int mm = 0;
                    if (m.Groups[2].Success)
                    {
                        string g = m.Groups[2].Value;
                        mm = g == "半" ? 30 : Num(g);
                    }
                    if (mm >= 0 && mm <= 59)
                    {
                        bool pm = t.Contains("下午") || t.Contains("傍晚") || t.Contains("晚上") || t.Contains("今晚") || t.Contains("明晚") || t.Contains("晚");
                        if (pm && hh < 12) hh += 12;
                        else if (t.Contains("中午") && hh < 11) hh += 12;
                        DateTime d = baseDate.AddHours(hh).AddMinutes(mm);
                        if (!daySpecified && d <= now) d = d.AddDays(1);
                        when = d;
                        hasTime = true;
                        return true;
                    }
                }
            }

            if (daySpecified)
            {
                when = baseDate.AddHours(9);
                hasTime = true;
                return true;
            }
            return false;
        }

        static string ExtractTitle(string t)
        {
            string s = t;
            s = Regex.Replace(s, "(提醒我|提醒一下|记得|别忘了|帮我记一下|帮我记|帮我|给我|加一个|添加一个|添加|新建|安排一个|安排|记一下|记个待办|待办|任务)", "");
            s = Regex.Replace(s, "^(一个|这个|那个|一下)", "");
            s = Regex.Replace(s, "(每天|每日|天天|每周|每星期|工作日|每小时)", "");
            s = Regex.Replace(s, "每\\s*[0-9一二两三四五六七八九十]+\\s*个?小时", "");
            s = Regex.Replace(s, "每\\s*[0-9一二两三四五六七八九十]+\\s*分钟", "");
            s = Regex.Replace(s, "([0-9一二两三四五六七八九十]+)\\s*个?小时(后|以后|之后)?", "");
            s = Regex.Replace(s, "([0-9一二两三四五六七八九十]+)\\s*分钟(后|以后|之后)?", "");
            s = Regex.Replace(s, "(今天|今晚|今早|明天|明早|明晚|后天)", "");
            s = Regex.Replace(s, "(下个?)?(周|星期)[一二三四五六日天]", "");
            s = Regex.Replace(s, "[0-9一二两三四五六七八九十]{1,2}\\s*[点時时:：]\\s*([0-9]{1,2}|半)?", "");
            s = s.Replace("上午", "").Replace("下午", "").Replace("早上", "").Replace("晚上", "").Replace("中午", "").Replace("凌晨", "");
            s = s.Trim('，', ',', '。', '.', '！', '!', '？', '?', ' ', '的', '后', '要', '在', '：', ':');
            return s.Length == 0 ? "待办" : s;
        }

        static string Human(DateTime when)
        {
            DateTime now = DateTime.Now;
            string day = when.Date == now.Date ? "今天" : (when.Date == now.Date.AddDays(1) ? "明天" : (when.Date == now.Date.AddDays(2) ? "后天" : when.ToString("M月d日")));
            return day + " " + when.ToString("HH:mm");
        }

        public static TalkResult Handle(string raw, TodoStore todos, HabitStore habits)
        {
            var r = new TalkResult();
            string t = Clean(raw);
            if (t.Length == 0) { r.Reply = "我在听～"; return r; }
            var parts = new List<string>();

            bool isReminder = t.Contains("提醒我") || t.Contains("提醒一下") || t.Contains("记得") || t.Contains("别忘了") ||
                              (t.Contains("提醒") && (t.Contains("分钟") || t.Contains("点") || t.Contains("小时"))) ||
                              t.Contains("加一个") || t.Contains("添加") || t.Contains("新建") || t.Contains("记一下") || t.Contains("记个") ||
                              t.Contains("帮我记") || t.Contains("记一个") || t.Contains("安排") || t.Contains("别忘了");

            bool drank = !isReminder && (t.Contains("喝水") || t.Contains("喝了水") || t.Contains("一杯水") || t.Contains("补水") || t.Contains("饮水") || t.Contains("倒水") || t.Contains("喝水了"));
            bool rested = !isReminder && (t.Contains("厕所") || t.Contains("洗手间") || t.Contains("休息") || t.Contains("站起来") || t.Contains("走动") || t.Contains("活动") || t.Contains("放松") || t.Contains("伸懒腰") || t.Contains("歇一会"));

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

            // 删除
            if (t.Contains("删掉") || t.Contains("删除") || t.Contains("去掉") || t.Contains("取消待办") || t.Contains("移除"))
            {
                string kw = AfterPrefix(t, "删掉");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "删除");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "去掉");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "移除");
                TodoItem it = Match(todos, kw);
                if (it != null)
                {
                    todos.Remove(it.Id);
                    todos.Save();
                    r.Changed = true;
                    handledTask = true;
                    parts.Add("已删除「" + it.Text + "」");
                }
                else parts.Add("没找到要删除的待办");
            }
            // 暂停
            else if (t.Contains("暂停") || t.Contains("停一下") || t.Contains("停止计时") || t.Contains("先停"))
            {
                string kw = AfterPrefix(t, "暂停");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "停一下");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "先停");
                TodoItem it = Match(todos, kw);
                if (it == null)
                {
                    foreach (TodoItem x in todos.Items) if (!x.Done && x.DueUtc() != null) { it = x; break; }
                }
                if (it != null && it.DueUtc() != null)
                {
                    todos.Stop(it.Id);
                    todos.Save();
                    r.Changed = true;
                    handledTask = true;
                    parts.Add("「" + it.Text + "」已暂停，还剩 " + TimeLeft(it));
                }
                else parts.Add("现在没有在计时的待办");
            }
            // 完成
            else if (t.Contains("完成") || t.Contains("做完") || t.Contains("搞定") || t.Contains("写完") || t.Contains("弄完") || t.Contains("交了"))
            {
                string kw = AfterPrefix(t, "完成");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "做完");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "写完");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "搞定");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "弄完");
                if (String.IsNullOrEmpty(kw))
                {
                    int cut2 = t.IndexOf("做完");
                    if (cut2 < 0) cut2 = t.IndexOf("写完");
                    if (cut2 < 0) cut2 = t.IndexOf("弄完");
                    if (cut2 < 0) cut2 = t.IndexOf("完成");
                    if (cut2 < 0) cut2 = t.IndexOf("搞定");
                    if (cut2 > 0) kw = Clean(t.Substring(0, cut2));
                }
                TodoItem it = Match(todos, kw);
                if (it == null && String.IsNullOrEmpty(kw))
                {
                    foreach (TodoItem x in todos.Items) if (!x.Done) { it = x; break; }
                }
                if (it != null)
                {
                    bool repeats = it.RepeatMin > 0;
                    int rep = it.RepeatMin;
                    todos.SetDone(it.Id, true);
                    todos.Save();
                    r.Changed = true;
                    handledTask = true;
                    parts.Add(repeats
                        ? "「" + it.Text + "」完成啦，下次 " + Fmt(DateTime.UtcNow.AddMinutes(rep)) + " 再提醒你"
                        : "「" + it.Text + "」完成啦，辛苦");
                }
                else parts.Add("没找到要完成的待办");
            }
            // 继续
            else if (t.Contains("继续") || t.Contains("接着") || t.Contains("开始写") || t.Contains("开始做") || t.Contains("开始学") || t.Contains("开始"))
            {
                string kw = AfterPrefix(t, "继续写作");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "继续写");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "继续");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "接着");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "开始写");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "开始做");
                if (String.IsNullOrEmpty(kw)) kw = AfterPrefix(t, "开始学");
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
                else if (!String.IsNullOrEmpty(kw)) parts.Add("没有找到「" + kw + "」这条待办");
            }
            // 新增（提醒 / 待办 / 时间安排）
            else if (isReminder)
            {
                DateTime when; bool hasTime;
                TryParseWhen(t, out when, out hasTime);
                int repeat = ParseRepeat(t);
                string title = ExtractTitle(t);
                int minutes = 25;
                Match dm = Regex.Match(t, "([0-9一二两三四五六七八九十]+)\\s*分钟");
                if (dm.Success && !hasTime) minutes = Math.Max(1, Math.Min(600, Num(dm.Groups[1].Value)));

                TodoItem it = todos.Add(title, minutes);
                it.RepeatMin = repeat;
                if (hasTime)
                {
                    it.Due = when.ToUniversalTime().ToString("o");
                    it.Minutes = Math.Max(1, (int)Math.Ceiling((when - DateTime.Now).TotalMinutes));
                }
                else if (repeat > 0)
                {
                    it.Due = DateTime.UtcNow.AddMinutes(repeat).ToString("o");
                }
                else
                {
                    it.Due = DateTime.UtcNow.AddMinutes(minutes).ToString("o");
                }
                todos.Save();
                r.Changed = true;
                handledTask = true;
                string whenTxt;
                if (hasTime) whenTxt = Human(when) + " 提醒你";
                else if (repeat == 1440) whenTxt = "每天提醒你";
                else if (repeat == 10080) whenTxt = "每周提醒你";
                else if (repeat == 60) whenTxt = "每小时提醒你";
                else if (repeat > 0) whenTxt = "每 " + repeat + " 分钟提醒你";
                else whenTxt = minutes + " 分钟后提醒你";
                parts.Add("已添加「" + title + "」，" + whenTxt + (hasTime && repeat > 0 ? "（重复）" : ""));
            }

            if (parts.Count == 0 && (t.Contains("进度") || t.Contains("待办") || t.Contains("还有什么") || t.Contains("接下来") || t.Contains("有哪些") || t.Contains("列表")))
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
                r.Reply = "我在听～ 可以跟我说「我喝了一杯水」「休息一下」「继续写作」「完成写作」「明天下午三点提醒我交作业」「每天八点提醒我打卡」";
            else
                r.Reply = String.Join("；", parts.ToArray());

            if (!handledTask && parts.Count > 0 && (drank || rested)) r.Changed = true;
            return r;
        }
    }

    public static class AiFlow
    {
        static readonly System.Web.Script.Serialization.JavaScriptSerializer ser = new System.Web.Script.Serialization.JavaScriptSerializer();

        static string BuildSystem(TodoStore todos, HabitStore habits)
        {
            var sb = new StringBuilder();
            sb.AppendLine("你是桌面小精灵的日程助手。请只输出 JSON，不要输出任何解释或代码块标记。");
            sb.AppendLine("当前时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "（星期" + "日一二三四五六".Substring((int)DateTime.Now.DayOfWeek, 1) + "）。");
            sb.AppendLine("现有待办：");
            foreach (TodoItem it in todos.Items)
            {
                DateTime? due = it.DueUtc();
                sb.AppendLine("- " + it.Text + (it.Done ? "（已完成）" : "") + (due != null ? "（提醒时间 " + due.Value.ToLocalTime().ToString("MM-dd HH:mm") + "）" : ""));
            }
            Habit h1 = habits.Find("water"), h2 = habits.Find("rest");
            sb.AppendLine("喝水间隔：" + (h1 == null ? 45 : h1.IntervalMin) + " 分钟；休息间隔：" + (h2 == null ? 60 : h2.IntervalMin) + " 分钟。");
            sb.AppendLine("JSON 结构：");
            sb.AppendLine("{\"reply\":\"给用户的一句简短中文回复（不超过20字）\",\"actions\":[");
            sb.AppendLine(" {\"type\":\"create\",\"title\":\"事项名\",\"due\":\"2026-12-15T15:00:00\",\"repeat\":0,\"minutes\":25},");
            sb.AppendLine(" {\"type\":\"continue\",\"title\":\"事项名\"},");
            sb.AppendLine(" {\"type\":\"pause\",\"title\":\"事项名\"},");
            sb.AppendLine(" {\"type\":\"complete\",\"title\":\"事项名\"},");
            sb.AppendLine(" {\"type\":\"delete\",\"title\":\"事项名\"},");
            sb.AppendLine(" {\"type\":\"drink\"}, {\"type\":\"rest\"}, {\"type\":\"status\"}]}");
            sb.AppendLine("规则：create 的 title 只保留事项名，去掉“提醒我/的待办”等；有明确时间就填本地时间 due，否则省略 due 并填 minutes（默认25）；重复用 repeat（分钟，0=不重复）；");
            sb.AppendLine("continue/pause/complete/delete 的 title 要尽量匹配现有待办标题；可以同时返回多个 action（例如既喝水又继续写作）；不要做用户没说的操作。");
            return sb.ToString();
        }

        static TodoItem FindTodo(TodoStore todos, string title)
        {
            if (String.IsNullOrEmpty(title)) return null;
            string kw = title.Trim();
            TodoItem exact = null;
            foreach (TodoItem it in todos.Items)
            {
                if (it.Text == kw) { exact = it; break; }
                if (exact == null && (it.Text.Contains(kw) || kw.Contains(it.Text))) exact = it;
            }
            return exact;
        }

        public static TalkResult Handle(string raw, TodoStore todos, HabitStore habits)
        {
            if (!Ai.Ready()) return null;
            string err;
            string content = Ai.Chat(BuildSystem(todos, habits), raw, out err);
            if (content == null)
            {
                PetData.Log("ai failed: " + err);
                return null;
            }
            return Apply(content, todos, habits);
        }

        public static TalkResult Apply(string content, TodoStore todos, HabitStore habits)
        {
            content = content.Trim();
            content = content.Trim();
            int a = content.IndexOf('{'), b = content.LastIndexOf('}');
            if (a < 0 || b <= a) { PetData.Log("ai bad json: " + content); return null; }
            Dictionary<string, object> root;
            try
            {
                root = ser.DeserializeObject(content.Substring(a, b - a + 1)) as Dictionary<string, object>;
            }
            catch (Exception ex)
            {
                PetData.Log("ai parse: " + ex.Message);
                return null;
            }
            if (root == null) return null;

            var r = new TalkResult();
            var parts = new List<string>();
            if (root.ContainsKey("reply") && root["reply"] != null)
            {
                string reply = Convert.ToString(root["reply"]);
                if (!String.IsNullOrEmpty(reply)) parts.Add(reply);
            }
            var actions = root.ContainsKey("actions") ? root["actions"] as object[] : null;
            if (actions != null)
            {
                foreach (object o in actions)
                {
                    var act = o as Dictionary<string, object>;
                    if (act == null) continue;
                    string type = act.ContainsKey("type") ? Convert.ToString(act["type"]) : "";
                    string title = act.ContainsKey("title") ? Convert.ToString(act["title"]) : "";
                    if (type == "create")
                    {
                        int minutes = act.ContainsKey("minutes") ? Convert.ToInt32(act["minutes"]) : 25;
                        if (minutes < 1) minutes = 25;
                        int repeat = act.ContainsKey("repeat") ? Convert.ToInt32(act["repeat"]) : 0;
                        DateTime due = DateTime.MinValue;
                        bool hasDue = false;
                        if (act.ContainsKey("due") && act["due"] != null)
                        {
                            string ds = Convert.ToString(act["due"]);
                            if (!String.IsNullOrEmpty(ds) && DateTime.TryParse(ds, out due)) hasDue = true;
                        }
                        if (String.IsNullOrEmpty(title)) title = "待办";
                        TodoItem it = todos.Add(title, minutes);
                        it.RepeatMin = repeat;
                        if (hasDue)
                        {
                            it.Due = due.ToUniversalTime().ToString("o");
                            it.Minutes = Math.Max(1, (int)Math.Ceiling((due - DateTime.Now).TotalMinutes));
                        }
                        else if (repeat > 0) it.Due = DateTime.UtcNow.AddMinutes(repeat).ToString("o");
                        else it.Due = DateTime.UtcNow.AddMinutes(minutes).ToString("o");
                        todos.Save();
                        r.Changed = true;
                    }
                    else if (type == "continue")
                    {
                        TodoItem it = FindTodo(todos, title);
                        if (it == null) { foreach (TodoItem x in todos.Items) if (!x.Done) { it = x; break; } }
                        if (it != null) { todos.Start(it.Id); todos.Save(); r.Changed = true; }
                    }
                    else if (type == "pause")
                    {
                        TodoItem it = FindTodo(todos, title);
                        if (it == null) { foreach (TodoItem x in todos.Items) if (!x.Done && x.DueUtc() != null) { it = x; break; } }
                        if (it != null) { todos.Stop(it.Id); todos.Save(); r.Changed = true; }
                    }
                    else if (type == "complete")
                    {
                        TodoItem it = FindTodo(todos, title);
                        if (it == null) { foreach (TodoItem x in todos.Items) if (!x.Done) { it = x; break; } }
                        if (it != null) { todos.SetDone(it.Id, true); todos.Save(); r.Changed = true; }
                    }
                    else if (type == "delete")
                    {
                        TodoItem it = FindTodo(todos, title);
                        if (it != null) { todos.Remove(it.Id); todos.Save(); r.Changed = true; }
                    }
                    else if (type == "drink") { habits.Log("water"); r.Changed = true; }
                    else if (type == "rest") { habits.Log("rest"); r.Changed = true; }
                }
            }
            r.Reply = parts.Count > 0 ? String.Join("；", parts.ToArray()) : "好的";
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
        Button sendBtn;
        Button aiBtn;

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

            aiBtn = new Button();
            aiBtn.Text = "AI";
            aiBtn.Font = new Font("Microsoft YaHei UI", 8.5f);
            aiBtn.Size = new Size(P(52), P(26));
            aiBtn.Location = new Point(P(236), P(13));
            aiBtn.FlatStyle = FlatStyle.Flat;
            aiBtn.FlatAppearance.BorderSize = 1;
            aiBtn.FlatAppearance.BorderColor = Color.FromArgb(220, 224, 234);
            aiBtn.BackColor = Color.White;
            aiBtn.ForeColor = Color.FromArgb(120, 127, 140);
            aiBtn.Cursor = Cursors.Hand;
            aiBtn.TabStop = false;
            aiBtn.Click += delegate
            {
                using (var f = new AiConfigForm()) f.ShowDialog(this);
                SyncAiButton();
            };
            Controls.Add(aiBtn);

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

            sendBtn = new Button();
            sendBtn.Text = "发送";
            sendBtn.Size = new Size(P(62), P(28));
            sendBtn.Location = new Point(P(262), P(174));
            sendBtn.FlatStyle = FlatStyle.Flat;
            sendBtn.FlatAppearance.BorderSize = 0;
            sendBtn.BackColor = Color.FromArgb(83, 103, 232);
            sendBtn.ForeColor = Color.White;
            sendBtn.Cursor = Cursors.Hand;
            sendBtn.TabStop = false;
            sendBtn.Click += delegate { Send(); };
            Controls.Add(sendBtn);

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

        void SyncAiButton()
        {
            if (aiBtn == null) return;
            aiBtn.Text = Ai.Ready() ? "AI 开" : "AI";
            aiBtn.ForeColor = Ai.Ready() ? Color.FromArgb(83, 103, 232) : Color.FromArgb(120, 127, 140);
        }

        void AppendResult(TalkResult r)
        {
            log.AppendText("小精灵：" + r.Reply + "\r\n");
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
            if (onReply != null) onReply(r.Reply);
            if (r.Changed && onChanged != null) onChanged();
        }

        void Send()
        {
            string text = (input.Text ?? "").Trim();
            if (text.Length == 0) return;
            input.Clear();
            log.AppendText("你：" + text + "\r\n");
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
            if (Ai.Ready())
            {
                mic.Enabled = false;
                if (sendBtn != null) { sendBtn.Enabled = false; sendBtn.Text = "…"; }
                string cap = text;
                var th = new System.Threading.Thread(delegate()
                {
                    TalkResult rr = AiFlow.Handle(cap, todos, habits);
                    if (rr == null)
                    {
                        rr = Intents.Handle(cap, todos, habits);
                        rr.Reply = "（AI 没连上，先用本地理解）" + rr.Reply;
                    }
                    BeginInvoke((Action)delegate
                    {
                        mic.Enabled = true;
                        if (sendBtn != null) { sendBtn.Enabled = true; sendBtn.Text = "发送"; }
                        AppendResult(rr);
                    });
                });
                th.IsBackground = true;
                th.Start();
            }
            else
            {
                AppendResult(Intents.Handle(text, todos, habits));
            }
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

    public class AiConfigForm : Form
    {
        readonly float k = 1f;
        TextBox endpoint, model, key;
        CheckBox enable;

        int P(int v) { return (int)Math.Round(v * k); }

        public AiConfigForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            if (k < 1f) k = 1f;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;
            ClientSize = new Size(P(400), P(330));
            Font = new Font("Microsoft YaHei UI", 9.5f);
            KeyPreview = true;
            Text = "AI 设置";

            var title = new Label();
            title.Text = "AI 理解设置";
            title.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(38, 43, 54);
            title.AutoSize = true;
            title.Location = new Point(P(18), P(14));
            Controls.Add(title);

            Controls.Add(MakeLabel("接口地址（OpenAI 兼容的 chat/completions）", 18, 48));
            endpoint = MakeBox(Ai.Config.Endpoint, 18, 68);
            Controls.Add(endpoint);

            Controls.Add(MakeLabel("模型", 18, 104));
            model = MakeBox(Ai.Config.Model, 18, 124);
            Controls.Add(model);

            Controls.Add(MakeLabel("API Key", 18, 160));
            key = MakeBox(Ai.Config.ApiKey, 18, 180);
            key.UseSystemPasswordChar = true;
            Controls.Add(key);

            enable = new CheckBox();
            enable.Text = "启用 AI 理解（关闭则用本地规则）";
            enable.Checked = Ai.Config.Enabled;
            enable.AutoSize = true;
            enable.Location = new Point(P(18), P(216));
            Controls.Add(enable);

            var hint = new Label();
            hint.Text = "待办和说话内容会发送给上面的接口；密钥只保存在本机 ai.json。";
            hint.Font = new Font("Microsoft YaHei UI", 8f);
            hint.ForeColor = Color.FromArgb(160, 166, 178);
            hint.AutoSize = false;
            hint.Size = new Size(P(364), P(20));
            hint.Location = new Point(P(18), P(242));
            Controls.Add(hint);

            var cancel = new Button();
            cancel.Text = "取消";
            cancel.Size = new Size(P(78), P(30));
            cancel.Location = new Point(P(198), P(282));
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderSize = 1;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(224, 228, 238);
            cancel.BackColor = Color.White;
            cancel.ForeColor = Color.FromArgb(90, 97, 110);
            cancel.Cursor = Cursors.Hand;
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);

            var save = new Button();
            save.Text = "保存";
            save.Size = new Size(P(78), P(30));
            save.Location = new Point(P(288), P(282));
            save.FlatStyle = FlatStyle.Flat;
            save.FlatAppearance.BorderSize = 0;
            save.BackColor = Color.FromArgb(83, 103, 232);
            save.ForeColor = Color.White;
            save.Cursor = Cursors.Hand;
            save.Click += delegate
            {
                Ai.Config.Endpoint = (endpoint.Text ?? "").Trim();
                Ai.Config.Model = (model.Text ?? "").Trim();
                Ai.Config.ApiKey = (key.Text ?? "").Trim();
                Ai.Config.Enabled = enable.Checked;
                Ai.Save();
                Close();
            };
            Controls.Add(save);

            using (var gp = Ui.Round(new Rectangle(0, 0, Width, Height), P(14))) Region = new Region(gp);
        }

        Label MakeLabel(string text, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = Color.FromArgb(90, 97, 110);
            l.Font = new Font("Microsoft YaHei UI", 8.5f);
            l.Location = new Point(P(x), P(y));
            return l;
        }

        TextBox MakeBox(string val, int x, int y)
        {
            var b = new TextBox();
            b.Text = val ?? "";
            b.BorderStyle = BorderStyle.FixedSingle;
            b.Font = new Font("Microsoft YaHei UI", 9.5f);
            b.Location = new Point(P(x), P(y));
            b.Size = new Size(P(364), P(28));
            return b;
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(228, 231, 240), Math.Max(1f, k)))
            using (var gp = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), P(14)))
            {
                e.Graphics.DrawPath(pen, gp);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }
    }
}
