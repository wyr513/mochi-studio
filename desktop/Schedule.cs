using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MochiDesk
{
    public class PeriodTime
    {
        public int Index;
        public string Start;
        public string End;
        public PeriodTime(int i, string s, string e) { Index = i; Start = s; End = e; }
    }

    public class Course
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Teacher { get; set; }
        public string Room { get; set; }
        public int Day { get; set; }      // 1=周一 .. 7=周日
        public int Start { get; set; }    // 起始节
        public int Span { get; set; }     // 连上几节
        public int WeekFrom { get; set; }
        public int WeekTo { get; set; }
        public int Parity { get; set; }   // 0=所有周 1=单周 2=双周
        public string Color { get; set; }
    }

    public class ScheduleStore
    {
        public List<Course> Courses { get; set; }
        public string FirstWeekMonday { get; set; }
        public int TotalWeeks { get; set; }

        string path;
        readonly JavaScriptSerializer ser = new JavaScriptSerializer();

        public static readonly PeriodTime[] Periods = new PeriodTime[] {
            new PeriodTime(1, "08:00", "08:50"),
            new PeriodTime(2, "09:00", "09:50"),
            new PeriodTime(3, "10:10", "11:00"),
            new PeriodTime(4, "11:10", "12:00"),
            new PeriodTime(5, "13:00", "13:50"),
            new PeriodTime(6, "14:00", "14:50"),
            new PeriodTime(7, "15:10", "16:00"),
            new PeriodTime(8, "16:10", "17:00"),
            new PeriodTime(9, "17:10", "18:00"),
            new PeriodTime(10, "18:40", "19:30"),
            new PeriodTime(11, "19:40", "20:30"),
            new PeriodTime(12, "20:40", "21:30")
        };

        public static readonly string[] Palette = new string[] {
            "#5b7cfa", "#f08aa8", "#57b894", "#f2a65a", "#9b7bf0", "#e0685f",
            "#3fa9d6", "#c9a227", "#7f8cff", "#46b3a0"
        };

        public ScheduleStore(string file)
        {
            path = file;
            Courses = new List<Course>();
            TotalWeeks = 20;
            DateTime mon = DateTime.Today;
            while (mon.DayOfWeek != DayOfWeek.Monday) mon = mon.AddDays(-1);
            FirstWeekMonday = mon.ToString("yyyy-MM-dd");
            try
            {
                if (File.Exists(path))
                {
                    var d = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        if (d.ContainsKey("firstWeekMonday")) FirstWeekMonday = Convert.ToString(d["firstWeekMonday"]);
                        if (d.ContainsKey("totalWeeks")) TotalWeeks = Convert.ToInt32(d["totalWeeks"]);
                        var list = d.ContainsKey("courses") ? d["courses"] as object[] : null;
                        if (list != null)
                        {
                            foreach (object o in list)
                            {
                                var c = o as Dictionary<string, object>;
                                if (c == null) continue;
                                var it = new Course();
                                it.Id = c.ContainsKey("id") ? Convert.ToString(c["id"]) : Guid.NewGuid().ToString("N");
                                it.Name = c.ContainsKey("name") ? Convert.ToString(c["name"]) : "";
                                it.Teacher = c.ContainsKey("teacher") ? Convert.ToString(c["teacher"]) : "";
                                it.Room = c.ContainsKey("room") ? Convert.ToString(c["room"]) : "";
                                it.Day = c.ContainsKey("day") ? Convert.ToInt32(c["day"]) : 1;
                                it.Start = c.ContainsKey("start") ? Convert.ToInt32(c["start"]) : 1;
                                it.Span = c.ContainsKey("span") ? Convert.ToInt32(c["span"]) : 1;
                                it.WeekFrom = c.ContainsKey("weekFrom") ? Convert.ToInt32(c["weekFrom"]) : 1;
                                it.WeekTo = c.ContainsKey("weekTo") ? Convert.ToInt32(c["weekTo"]) : TotalWeeks;
                                it.Parity = ParseParity(c.ContainsKey("parity") ? c["parity"] : null);
                                it.Color = c.ContainsKey("color") ? Convert.ToString(c["color"]) : "";
                                if (it.Name.Length > 0) Courses.Add(it);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                PetData.Log("schedule load: " + ex.Message);
            }
        }

        public void Save()
        {
            try
            {
                var arr = new List<Dictionary<string, object>>();
                foreach (Course c in Courses)
                {
                    var d = new Dictionary<string, object>();
                    d["id"] = c.Id;
                    d["name"] = c.Name;
                    d["teacher"] = c.Teacher;
                    d["room"] = c.Room;
                    d["day"] = c.Day;
                    d["start"] = c.Start;
                    d["span"] = c.Span;
                    d["weekFrom"] = c.WeekFrom;
                    d["weekTo"] = c.WeekTo;
                    d["parity"] = c.Parity;
                    d["color"] = c.Color;
                    arr.Add(d);
                }
                var root = new Dictionary<string, object>();
                root["firstWeekMonday"] = FirstWeekMonday;
                root["totalWeeks"] = TotalWeeks;
                root["courses"] = arr;
                File.WriteAllText(path, ser.Serialize(root), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                PetData.Log("schedule save: " + ex.Message);
            }
        }

        public DateTime FirstMonday()
        {
            DateTime d;
            if (DateTime.TryParse(FirstWeekMonday, out d)) return d.Date;
            return DateTime.Today;
        }

        public int CurrentWeek(DateTime now)
        {
            DateTime first = FirstMonday();
            int w = (int)Math.Floor((now.Date - first).TotalDays / 7) + 1;
            if (w < 1) w = 1;
            return w;
        }

        public DateTime StartOfWeek(int week)
        {
            return FirstMonday().AddDays((week - 1) * 7);
        }

        public static bool WeekMatches(Course c, int week)
        {
            if (week < c.WeekFrom || week > c.WeekTo) return false;
            if (c.Parity == 1 && week % 2 == 0) return false;
            if (c.Parity == 2 && week % 2 != 0) return false;
            return true;
        }

        public static int ParseParity(object v)
        {
            if (v == null) return 0;
            string s = Convert.ToString(v);
            if (s == "1" || s.Contains("单")) return 1;
            if (s == "2" || s.Contains("双")) return 2;
            return 0;
        }

        public List<Course> CoursesOn(int day, int week)
        {
            var list = new List<Course>();
            foreach (Course c in Courses)
            {
                if (c.Day == day && WeekMatches(c, week)) list.Add(c);
            }
            list.Sort(delegate(Course a, Course b) { return a.Start.CompareTo(b.Start); });
            return list;
        }

        public static DateTime PeriodStart(int period, DateTime date)
        {
            string s = "08:00";
            foreach (PeriodTime p in Periods) if (p.Index == period) { s = p.Start; break; }
            string[] hm = s.Split(':');
            return date.Date.AddHours(Convert.ToInt32(hm[0])).AddMinutes(Convert.ToInt32(hm[1]));
        }

        public static DateTime PeriodEnd(int period, DateTime date)
        {
            string s = "08:50";
            foreach (PeriodTime p in Periods) if (p.Index == period) { s = p.End; break; }
            string[] hm = s.Split(':');
            return date.Date.AddHours(Convert.ToInt32(hm[0])).AddMinutes(Convert.ToInt32(hm[1]));
        }

        public Course NextCourse(DateTime now)
        {
            int week = CurrentWeek(now);
            List<Course> todays = CoursesOn(ToDay(now.DayOfWeek), week);
            foreach (Course c in todays)
            {
                DateTime st = PeriodStart(c.Start, now);
                if (st >= now) return c;
            }
            return null;
        }

        public static int ToDay(DayOfWeek w)
        {
            return w == DayOfWeek.Sunday ? 7 : (int)w;
        }

        public static string DayName(int d)
        {
            string[] names = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
            return (d >= 1 && d <= 7) ? names[d - 1] : "周一";
        }

        public static int ParseDay(string s)
        {
            if (String.IsNullOrEmpty(s)) return 1;
            s = s.Trim();
            if (s.Contains("一")) return 1;
            if (s.Contains("二")) return 2;
            if (s.Contains("三")) return 3;
            if (s.Contains("四")) return 4;
            if (s.Contains("五")) return 5;
            if (s.Contains("六")) return 6;
            if (s.Contains("日") || s.Contains("天")) return 7;
            if (s.Contains("Mon")) return 1;
            if (s.Contains("Tue")) return 2;
            if (s.Contains("Wed")) return 3;
            if (s.Contains("Thu")) return 4;
            if (s.Contains("Fri")) return 5;
            if (s.Contains("Sat")) return 6;
            if (s.Contains("Sun")) return 7;
            int n;
            if (int.TryParse(s, out n) && n >= 1 && n <= 7) return n;
            return 1;
        }

        public List<Course> CoursesOnForWeek(int week)
        {
            var list = new List<Course>();
            foreach (Course c in Courses)
            {
                if (WeekMatches(c, week)) list.Add(c);
            }
            return list;
        }

        public static string ColorFor(int index)
        {
            return Palette[Math.Abs(index) % Palette.Length];
        }

        // ---------- 导入 ----------
        public string Import(string file)
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            string ext = Path.GetExtension(file).ToLower();
            if (ext == ".json" || text.TrimStart().StartsWith("{")) return ImportJson(text);
            if (ext == ".ics" || text.Contains("BEGIN:VCALENDAR")) return ImportIcs(text);
            return ImportLines(text);
        }

        public string ImportJson(string text)
        {
            int added = 0;
            try
            {
                var d = ser.DeserializeObject(text) as Dictionary<string, object>;
                if (d == null) return "导入失败：不是有效的 JSON";
                if (d.ContainsKey("firstWeekMonday")) FirstWeekMonday = Convert.ToString(d["firstWeekMonday"]);
                if (d.ContainsKey("totalWeeks")) TotalWeeks = Convert.ToInt32(d["totalWeeks"]);
                var list = d.ContainsKey("courses") ? d["courses"] as object[] : null;
                if (list != null)
                {
                    foreach (object o in list)
                    {
                        var c = o as Dictionary<string, object>;
                        if (c == null) continue;
                        var it = new Course();
                        it.Id = Guid.NewGuid().ToString("N");
                        it.Name = c.ContainsKey("name") ? Convert.ToString(c["name"]) : "";
                        it.Teacher = c.ContainsKey("teacher") ? Convert.ToString(c["teacher"]) : "";
                        it.Room = c.ContainsKey("room") ? Convert.ToString(c["room"]) : "";
                        it.Day = c.ContainsKey("day") ? Convert.ToInt32(c["day"]) : 1;
                        it.Start = c.ContainsKey("start") ? Convert.ToInt32(c["start"]) : (c.ContainsKey("startPeriod") ? Convert.ToInt32(c["startPeriod"]) : 1);
                        it.Span = c.ContainsKey("span") ? Convert.ToInt32(c["span"]) : 1;
                        it.WeekFrom = c.ContainsKey("weekFrom") ? Convert.ToInt32(c["weekFrom"]) : 1;
                        it.WeekTo = c.ContainsKey("weekTo") ? Convert.ToInt32(c["weekTo"]) : TotalWeeks;
                        it.Parity = ParseParity(c.ContainsKey("parity") ? c["parity"] : null);
                        it.Color = c.ContainsKey("color") ? Convert.ToString(c["color"]) : ColorFor(Courses.Count);
                        if (it.Name.Length > 0) { Courses.Add(it); added++; }
                    }
                }
                Save();
            }
            catch (Exception ex)
            {
                return "导入失败：" + ex.Message;
            }
            return "已导入 " + added + " 门课程";
        }

        public string ImportLines(string text)
        {
            int added = 0;
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("课程") || line.StartsWith("name,") || line.StartsWith("课程名")) continue;
                Course c = null;
                if (line.Contains(",")) c = ParseCsvLine(line);
                else c = ParseFreeLine(line);
                if (c != null) { c.Id = Guid.NewGuid().ToString("N"); if (String.IsNullOrEmpty(c.Color)) c.Color = ColorFor(Courses.Count); Courses.Add(c); added++; }
            }
            Save();
            return added > 0 ? "已导入 " + added + " 门课程" : "没认出课表格式（支持 CSV 或「周一 1-2节 课程名 @地点 1-16周」）";
        }

        Course ParseCsvLine(string line)
        {
            string[] p = line.Split(',');
            if (p.Length < 3) return null;
            var c = new Course();
            c.Name = p[0].Trim();
            c.Teacher = p.Length > 1 ? p[1].Trim() : "";
            c.Room = p.Length > 2 ? p[2].Trim() : "";
            c.Day = ParseDay(p.Length > 3 ? p[3] : "周一");
            string[] span = (p.Length > 4 ? p[4] : "1").Trim().Split('-');
            c.Start = Math.Max(1, Math.Min(12, Int(span[0], 1)));
            c.Span = span.Length > 1 ? Math.Max(1, Int(span[1], c.Start) - c.Start + 1) : 1;
            c.Span = Math.Max(1, Math.Min(6, c.Span));
            string wcol = (p.Length > 5 ? p[5] : ("1-" + TotalWeeks)).Trim();
            if (wcol.Contains("单")) c.Parity = 1;
            else if (wcol.Contains("双")) c.Parity = 2;
            wcol = wcol.Replace("单周", "").Replace("双周", "").Replace("单", "").Replace("双", "").Trim().TrimEnd('周');
            string[] weeks = wcol.Split('-');
            c.WeekFrom = Math.Max(1, Int(weeks[0], 1));
            c.WeekTo = weeks.Length > 1 ? Math.Max(c.WeekFrom, Int(weeks[1], TotalWeeks)) : TotalWeeks;
            c.Color = ColorFor(Courses.Count);
            return c.Name.Length > 0 ? c : null;
        }

        Course ParseFreeLine(string line)
        {
            var c = new Course();
            c.Name = "";
            c.Teacher = "";
            c.Room = "";
            string s = line;
            if (s.Contains("单周")) { c.Parity = 1; s = s.Replace("单周", ""); }
            else if (s.Contains("双周")) { c.Parity = 2; s = s.Replace("双周", ""); }
            // 地点 @xxx
            int at = s.IndexOf('@');
            if (at >= 0) { c.Room = s.Substring(at + 1).Trim(); s = s.Substring(0, at); }
            // 周次 1-16周
            var m = System.Text.RegularExpressions.Regex.Match(s, "(\\d+)\\s*[-~]\\s*(\\d+)\\s*周");
            if (m.Success)
            {
                c.WeekFrom = Convert.ToInt32(m.Groups[1].Value);
                c.WeekTo = Convert.ToInt32(m.Groups[2].Value);
                s = s.Remove(m.Index, m.Length);
            }
            else
            {
                m = System.Text.RegularExpressions.Regex.Match(s, "第?\\s*(\\d+)\\s*周");
                if (m.Success) { c.WeekFrom = c.WeekTo = Convert.ToInt32(m.Groups[1].Value); s = s.Remove(m.Index, m.Length); }
            }
            if (c.WeekFrom == 0) c.WeekFrom = 1;
            if (c.WeekTo == 0) c.WeekTo = TotalWeeks;
            // 星期
            m = System.Text.RegularExpressions.Regex.Match(s, "(周|星期)\\s*([一二三四五六日天])");
            if (m.Success)
            {
                c.Day = ParseDay(m.Groups[2].Value);
                s = s.Remove(m.Index, m.Length);
            }
            else c.Day = 1;
            // 节次 1-2节
            m = System.Text.RegularExpressions.Regex.Match(s, "第?\\s*(\\d+)\\s*(?:-|~|至|到)\\s*(\\d+)\\s*节?");
            if (m.Success)
            {
                c.Start = Math.Max(1, Math.Min(12, Convert.ToInt32(m.Groups[1].Value)));
                int end = Math.Max(c.Start, Math.Min(12, Convert.ToInt32(m.Groups[2].Value)));
                c.Span = Math.Max(1, Math.Min(6, end - c.Start + 1));
                s = s.Remove(m.Index, m.Length);
            }
            else
            {
                m = System.Text.RegularExpressions.Regex.Match(s, "第?\\s*(\\d+)\\s*节");
                if (m.Success)
                {
                    c.Start = Math.Max(1, Math.Min(12, Convert.ToInt32(m.Groups[1].Value)));
                    c.Span = 1;
                    s = s.Remove(m.Index, m.Length);
                }
            }
            if (c.Start == 0) c.Start = 1;
            if (c.Span == 0) c.Span = 1;
            c.Name = s.Trim(' ', ',', '，', ';', '；', '-', '—', '|');
            if (c.Name.Length == 0) return null;
            return c;
        }

        static int Int(string s, int def)
        {
            int n;
            return int.TryParse((s ?? "").Trim(), out n) ? n : def;
        }

        // 简易 ICS 支持（从高校日历/WakeUp 导出的 .ics）
        public string ImportIcs(string text)
        {
            int added = 0;
            text = text.Replace("\r\n", "\n").Replace("\r", "\n");
            text = System.Text.RegularExpressions.Regex.Replace(text, "\n[ \\t]", "");
            string[] events = text.Split(new string[] { "BEGIN:VEVENT" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string ev in events)
            {
                if (!ev.Contains("END:VEVENT")) continue;
                var c = new Course();
                c.Teacher = ""; c.Room = ""; c.Span = 1;
                string sum = GetProp(ev, "SUMMARY");
                string loc = GetProp(ev, "LOCATION");
                string dt = GetProp(ev, "DTSTART");
                string rrule = GetProp(ev, "RRULE");
                if (sum.Length == 0 || dt.Length < 8) continue;
                c.Name = sum.Replace("\\,", ",");
                c.Room = loc;
                DateTime start;
                if (!DateTime.TryParseExact(dt.Substring(0, Math.Min(8, dt.Length)), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
                {
                    if (!DateTime.TryParse(dt, out start)) continue;
                }
                c.Day = ToDay(start.DayOfWeek);
                string hm = dt.Length >= 15 ? dt.Substring(9, 6) : "080000";
                int hh = Int(hm.Substring(0, 2), 8), mm = hm.Length >= 4 ? Int(hm.Substring(2, 2), 0) : 0;
                c.Start = PeriodForTime(hh * 60 + mm);
                if (rrule.Contains("UNTIL="))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(rrule, "UNTIL=(\\d{8})");
                    if (m.Success)
                    {
                        DateTime until;
                        if (DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out until))
                        {
                            DateTime first = FirstMonday();
                            c.WeekFrom = Math.Max(1, (int)Math.Floor((start.Date - first).TotalDays / 7) + 1);
                            c.WeekTo = Math.Max(c.WeekFrom, (int)Math.Floor((until.Date - first).TotalDays / 7) + 1);
                        }
                    }
                }
                if (c.WeekFrom == 0) c.WeekFrom = 1;
                if (c.WeekTo == 0) c.WeekTo = TotalWeeks;
                c.Color = ColorFor(Courses.Count);
                c.Id = Guid.NewGuid().ToString("N");
                Courses.Add(c);
                added++;
            }
            Save();
            return added > 0 ? "已导入 " + added + " 个日程" : "没有找到可用的日程";
        }

        static string GetProp(string ev, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(ev, key + "[^:\\n]*:([^\\n]*)");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        static int PeriodForTime(int minutes)
        {
            int best = 1, bestDiff = int.MaxValue;
            foreach (PeriodTime p in Periods)
            {
                string[] hm = p.Start.Split(':');
                int m = Convert.ToInt32(hm[0]) * 60 + Convert.ToInt32(hm[1]);
                int d = Math.Abs(m - minutes);
                if (d < bestDiff) { bestDiff = d; best = p.Index; }
            }
            return best;
        }

        public string ExportJson()
        {
            var arr = new List<Dictionary<string, object>>();
            foreach (Course c in Courses)
            {
                var d = new Dictionary<string, object>();
                d["name"] = c.Name; d["teacher"] = c.Teacher; d["room"] = c.Room;
                d["day"] = c.Day; d["start"] = c.Start; d["span"] = c.Span;
                d["weekFrom"] = c.WeekFrom; d["weekTo"] = c.WeekTo; d["parity"] = c.Parity; d["color"] = c.Color;
                arr.Add(d);
            }
            var root = new Dictionary<string, object>();
            root["format"] = "mochi-timetable";
            root["version"] = 1;
            root["firstWeekMonday"] = FirstWeekMonday;
            root["totalWeeks"] = TotalWeeks;
            root["courses"] = arr;
            return ser.Serialize(root);
        }
    }
}
