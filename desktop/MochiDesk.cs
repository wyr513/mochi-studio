using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using System.Windows.Forms;

namespace MochiDesk
{
    public static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        public static string AppDir()
        {
            string l = Environment.GetEnvironmentVariable("MOCHI_LAUNCHER");
            if (!String.IsNullOrEmpty(l) && File.Exists(l)) return Path.GetDirectoryName(l);
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        static void EnsureProtocol()
        {
            try
            {
                string exe = Application.ExecutablePath;
                string launcher = Environment.GetEnvironmentVariable("MOCHI_LAUNCHER");
                string command;
                string iconPath;
                if (!String.IsNullOrEmpty(launcher) && File.Exists(launcher))
                {
                    command = "\"powershell.exe\" -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File \"" +
                              launcher + "\" --protocol \"%1\"";
                    iconPath = Path.Combine(Path.GetDirectoryName(launcher), "mochi.ico");
                }
                else
                {
                    command = "\"" + exe + "\" --protocol \"%1\"";
                    iconPath = Path.Combine(Path.GetDirectoryName(exe), "mochi.ico");
                }
                PetData.Log("protocol command: " + command);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\mochi"))
                {
                    k.SetValue("", "URL:Mochi Desktop Pet");
                    k.SetValue("URL Protocol", "");
                    using (RegistryKey icon = k.CreateSubKey("DefaultIcon"))
                        icon.SetValue("", (File.Exists(iconPath) ? iconPath : exe) + ",0");
                    using (RegistryKey cmd = k.CreateSubKey(@"shell\open\command"))
                        cmd.SetValue("", command);
                }
                PetData.Log("protocol registered: " + command);
            }
            catch (Exception ex)
            {
                PetData.Log("protocol reg fail: " + ex.Message);
            }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { PetData.Log("UNHANDLED " + e.ExceptionObject); };
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { PetData.Log("THREAD " + e.Exception); };
            PetData.Log("=== start args=" + args.Length);
            SetProcessDPIAware();
            bool wantsImport = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--protocol") { wantsImport = true; continue; }
                if (args[i].StartsWith("mochi:", StringComparison.OrdinalIgnoreCase) &&
                    args[i].IndexOf("import", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    wantsImport = true;
                }
            }

            bool created;
            using (var mutex = new System.Threading.Mutex(true, "MochiDeskPet_SingleInstance", out created))
            {
                if (!created)
                {
                    PetData.Log("second instance -> broadcast import");
                    PetForm.BroadcastImport();
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string store = Environment.GetEnvironmentVariable("MOCHI_HOME");
                if (String.IsNullOrEmpty(store))
                    store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MochiDesk");
                try
                {
                    Directory.CreateDirectory(store);
                    string probe = Path.Combine(store, ".probe");
                    File.WriteAllText(probe, "1");
                    File.Delete(probe);
                }
                catch
                {
                    store = AppDir();
                }
                PetData.LogPath = Path.Combine(store, "mochidesk.log");
                PetData.Log("store=" + store);
                EnsureProtocol();
                string petPath = Path.Combine(store, "pet.mochipet");

                if (args.Length > 0 && File.Exists(args[0]) && args[0].ToLower().EndsWith(".mochipet"))
                {
                    try { File.Copy(args[0], petPath, true); } catch { }
                }
                if (!File.Exists(petPath))
                {
                    string bundled = Path.Combine(AppDir(), "pet.mochipet");
                    if (File.Exists(bundled))
                    {
                        try { File.Copy(bundled, petPath, true); } catch { }
                    }
                }

                PetData pet = null;
                try { pet = PetData.Load(petPath); } catch (Exception ex) { PetData.Log("load fail: " + ex.Message); }
                PetData.Log("pet " + (pet == null ? "null" : pet.Frames.Count + " frames " + pet.Name));
                Config cfg = Config.Load(Path.Combine(store, "config.json"));
                PetData.Log("run");
        PetForm form = null;
        try
        {
            form = new PetForm(pet, store, cfg);
            PetData.Log("form created");
            if (wantsImport) form.RequestImportSoon();
        }
        catch (Exception ex) { PetData.Log("form fail: " + ex); }
        if (form == null) return;
        Application.Run(form);
        PetData.Log("exit run");
            }
        }
    }

    public class PetData
    {
        public string Name = "Mochi";
        public int CellW = 600;
        public int CellH = 680;
        public List<string> Keys = new List<string>();
        public List<Bitmap> Frames = new List<Bitmap>();


        public static string LogPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MochiDesk", "mochidesk.log");
        public static void Log(string msg)
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LogPath));
                System.IO.File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }
        public static PetData Load(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException(path);
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }

        public static PetData Parse(string json)
        {
            if (String.IsNullOrEmpty(json)) throw new Exception("empty pet file");
            var ser = new JavaScriptSerializer();
            var d = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("sheet")) throw new Exception("bad pet file");
            if (d.ContainsKey("format") && Convert.ToString(d["format"]) != "mochi-pet")
                throw new Exception("not a mochi-pet file");

            var pd = new PetData();
            if (d.ContainsKey("name") && d["name"] != null) pd.Name = Convert.ToString(d["name"]);
            if (d.ContainsKey("cellW")) pd.CellW = Convert.ToInt32(d["cellW"]);
            if (d.ContainsKey("cellH")) pd.CellH = Convert.ToInt32(d["cellH"]);
            if (pd.CellW < 100 || pd.CellW > 2000 || pd.CellH < 100 || pd.CellH > 2000)
                throw new Exception("bad cell size");
            if (d.ContainsKey("frames") && d["frames"] is object[])
            {
                foreach (object o in (object[])d["frames"]) pd.Keys.Add(Convert.ToString(o));
            }

            string sheet = Convert.ToString(d["sheet"]);
            int comma = sheet.IndexOf(',');
            if (comma < 0) throw new Exception("bad sheet");
            byte[] bytes = Convert.FromBase64String(sheet.Substring(comma + 1));

            Bitmap full;
            using (var ms = new MemoryStream(bytes))
            using (var img = Image.FromStream(ms))
            {
                full = new Bitmap(img);
            }
            int cols = full.Width / pd.CellW;
            for (int i = 0; i < cols; i++)
            {
                Rectangle r = new Rectangle(i * pd.CellW, 0, pd.CellW, pd.CellH);
                pd.Frames.Add(full.Clone(r, PixelFormat.Format32bppArgb));
            }
            full.Dispose();
            if (pd.Frames.Count == 0) throw new Exception("no frames");
            return pd;
        }

        public int IndexOf(string key)
        {
            for (int i = 0; i < Keys.Count; i++)
            {
                if (String.Equals(Keys[i], key, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }
    }

    public class Config
    {
        public int X = -1;
        public int Y = -1;
        public float Zoom = 0.55f;

        public static Config Load(string path)
        {
            var cfg = new Config();
            try
            {
                if (File.Exists(path))
                {
                    var ser = new JavaScriptSerializer();
                    var d = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        if (d.ContainsKey("x")) cfg.X = Convert.ToInt32(d["x"]);
                        if (d.ContainsKey("y")) cfg.Y = Convert.ToInt32(d["y"]);
                        if (d.ContainsKey("zoom")) cfg.Zoom = (float)Convert.ToDouble(d["zoom"]);
                    }
                }
            }
            catch { }
            return cfg;
        }

        public void Save(string path)
        {
            try
            {
                var d = new Dictionary<string, object>();
                d["x"] = X;
                d["y"] = Y;
                d["zoom"] = Zoom;
                var ser = new JavaScriptSerializer();
                File.WriteAllText(path, ser.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }
    }

    public class Particle
    {
        public float X, Y, VX, VY, Size, Life, Age;
        public int Kind; // 0 heart, 1 star, 2 zzz
    }

    public class PetForm : Form
    {
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOPMOST = 0x00000008;
        const int WM_NCHITTEST = 0x0084;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONUP = 0x0202;
        const int WM_RBUTTONUP = 0x0205;
        const int WM_MOUSEMOVE = 0x0200;
        const int WM_SETCURSOR = 0x0020;
        const int HTCLIENT = 1;
        const int HTTRANSPARENT = -1;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public int bmiColors; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

        PetData pet;
        string storeDir;
        string configPath;
        Config cfg;

        Bitmap surface;
        Graphics gfx;
        IntPtr memDc, dib, oldObj;
        int surfW, surfH, spriteW, spriteH, padL, padR, padTop, padBottom;
        float S = 1f;

        Timer timer;
        double t;
        float hopY, hopV, land, bob, lean;
        bool sleeping;
        double blinkUntil, happyUntil, eatUntil, nextBlink, nextZzz;
        readonly List<Particle> particles = new List<Particle>();
        string bubble;
        double bubbleUntil;
        readonly Random rnd = new Random();

        int renderCount;
        bool dragging, moved;
        Point dragStart, winStart;
        int lastClick;
        DateTime hoverStart;
        TodoStore todos;
        TodoPanel todoPanel;
        HabitStore habitsStore;
        TalkWindow talk;
        ScheduleStore sched;
        ScheduleWindow schedWin;
        readonly System.Collections.Generic.HashSet<string> schedNotified = new System.Collections.Generic.HashSet<string>();
        Timer todoTimer;

        System.Collections.Generic.List<MenuEntry> menuEntries;
        PetMenuForm petMenu;
        MenuEntry sleepEntry;
        NotifyIcon tray;

        BridgeServer bridge;
        Timer importTimer;
        int importTries;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        static readonly uint WM_IMPORT = RegisterWindowMessage("MochiDesk.Import.Pet");


        static readonly string[] PetLines = { "嘿嘿～", "再摸一下嘛", "好舒服…", "最喜欢你了", "咕噜咕噜", "嗯？" };
        static readonly string[] FeedLines = { "好吃！", "还要一块！", "嚼嚼嚼…", "好甜～" };
        static readonly string[] PlayLines = { "再来一次！", "接住啦！", "转圈圈～" };
        static readonly string[] SleepLines = { "晚安…", "呼…呼…" };
        static readonly string[] WakeLines = { "唔…醒了", "早上好～" };
        static readonly string[] IdleLines = { "在想什么呢…", "今天也要加油", "陪我玩一会儿吧", "哼歌～" };

        public PetForm(PetData data, string store, Config config)
        {
            pet = data;
            storeDir = store;
            cfg = config;
            configPath = Path.Combine(storeDir, "config.json");

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            SetStyle(ControlStyles.Opaque, true);
            DoubleBuffered = false;
            Text = "Mochi 桌面精灵";
            Cursor = Cursors.Hand;

            BuildMenu();
            BuildTray();
            Relayout();
            PlaceWindow();

            timer = new Timer();
            timer.Interval = 33;
            timer.Tick += OnTick;
            timer.Start();
            t = 0;

            nextBlink = 2.0;
            nextZzz = t + 1.0;

            bridge = new BridgeServer();
            if (!bridge.Start(this)) PetData.Log("bridge unavailable");

            todos = new TodoStore(Path.Combine(storeDir, "todos.json"));
            habitsStore = new HabitStore(Path.Combine(storeDir, "habits.json"));
            Ai.Init(storeDir);
            sched = new ScheduleStore(Path.Combine(storeDir, "timetable.json"));
            todoTimer = new Timer();
            todoTimer.Interval = 1000;
            todoTimer.Tick += OnTodoTick;
            todoTimer.Start();


        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        // ---------- 布局 ----------
        void MeasureDpi()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                S = g.DpiX / 96f;
            }
        }

        void Relayout()
        {
            MeasureDpi();
            float zoom = cfg.Zoom;
            if (zoom < 0.35f) zoom = 0.35f;
            if (zoom > 2.2f) zoom = 2.2f;
            spriteW = (int)(300 * S * zoom);
            spriteH = (int)(340 * S * zoom);
            padL = (int)(140 * S);
            padR = (int)(24 * S);
            padTop = (int)(120 * S);
            padBottom = (int)(24 * S);
            surfW = spriteW + padL + padR;
            surfH = spriteH + padTop + padBottom;

            DestroySurface();
            var bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = surfW;
            bmi.bmiHeader.biHeight = -surfH;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            bmi.bmiHeader.biSizeImage = surfW * surfH * 4;
            IntPtr bits;
            dib = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out bits, IntPtr.Zero, 0);
            memDc = CreateCompatibleDC(IntPtr.Zero);
            oldObj = SelectObject(memDc, dib);
            surface = new Bitmap(surfW, surfH, surfW * 4, PixelFormat.Format32bppPArgb, bits);
            gfx = Graphics.FromImage(surface);
            gfx.SmoothingMode = SmoothingMode.AntiAlias;
            gfx.InterpolationMode = InterpolationMode.HighQualityBicubic;
            gfx.PixelOffsetMode = PixelOffsetMode.HighQuality;
            gfx.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            ClientSize = new Size(surfW, surfH);
            PetData.Log("surface " + surfW + "x" + surfH + " sprite " + spriteW + "x" + spriteH + " dib=" + dib.ToInt64() + " S=" + S);
        }

        void DestroySurface()
        {
            if (gfx != null) { gfx.Dispose(); gfx = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDc != IntPtr.Zero)
            {
                if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
                DeleteDC(memDc);
                memDc = IntPtr.Zero;
            }
            if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
        }

        void PlaceWindow()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int maxX = Math.Max(wa.Left, wa.Right - surfW);
            int maxY = Math.Max(wa.Top, wa.Bottom - surfH);
            int x = Math.Max(wa.Left, Math.Min(cfg.X, maxX));
            int y = Math.Max(wa.Top, Math.Min(cfg.Y, maxY));
            if (cfg.X < 0 || cfg.Y < 0)
            {
                x = maxX - (int)(12 * S);
                y = maxY - (int)(8 * S);
            }
            Location = new Point(x, y);
        }

        // ---------- 菜单 ----------
        void BuildMenu()
        {
            menuEntries = new System.Collections.Generic.List<MenuEntry>();
            menuEntries.Add(new MenuEntry("抚摸", delegate { DoPet(); }));
            menuEntries.Add(new MenuEntry("喂食", delegate { DoFeed(); }));
            menuEntries.Add(new MenuEntry("玩耍", delegate { DoPlay(); }));
            sleepEntry = new MenuEntry("睡觉", delegate { ToggleSleep(); });
            menuEntries.Add(sleepEntry);
            menuEntries.Add(MenuEntry.Separator());
            menuEntries.Add(new MenuEntry("放大一点", delegate { ZoomBy(1.12f); }));
            menuEntries.Add(new MenuEntry("缩小一点", delegate { ZoomBy(1f / 1.12f); }));
            menuEntries.Add(new MenuEntry("回到右下角", delegate { ResetPosition(); }));
            menuEntries.Add(new MenuEntry("待办清单…", delegate { OpenTodo(); }));
            menuEntries.Add(new MenuEntry("和小精灵说话…", delegate { OpenTalk(); }));
            menuEntries.Add(new MenuEntry("课表…", delegate { OpenSchedule(); }));
            menuEntries.Add(new MenuEntry("导入角色…", delegate { ImportPet(); }));
            menuEntries.Add(MenuEntry.Separator());
            menuEntries.Add(new MenuEntry("退出", delegate { CloseApp(); }));
        }

        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.Text = "Mochi 桌面精灵";
            try
            {
                using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        if (pet != null && pet.Frames.Count > 0) g.DrawImage(pet.Frames[0], new Rectangle(1, 0, 30, 34));
                    }
                    tray.Icon = Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { tray.Icon = SystemIcons.Application; }
            var tm = new ContextMenuStrip();
            tm.ShowImageMargin = false;
            tm.Items.Add("显示 / 隐藏", null, delegate { Visible = !Visible; });
            tm.Items.Add("待办清单…", null, delegate { OpenTodo(); });
            tm.Items.Add("和小精灵说话…", null, delegate { OpenTalk(); });
            tm.Items.Add("课表…", null, delegate { OpenSchedule(); });
            tm.Items.Add("导入角色…", null, delegate { ImportPet(); });
            tm.Items.Add("回到右下角", null, delegate { ResetPosition(); });
            tm.Items.Add(new ToolStripSeparator());
            tm.Items.Add("退出", null, delegate { CloseApp(); });
            tray.ContextMenuStrip = tm;
            tray.DoubleClick += delegate { Visible = !Visible; };
            tray.Visible = true;
        }

        void CloseApp()
        {
            SaveConfig();
            timer.Stop();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            DestroySurface();
            Application.Exit();
        }

        void SaveConfig()
        {
            cfg.X = Left;
            cfg.Y = Top;
            cfg.Save(configPath);
        }

        void ResetPosition()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - surfW - (int)(12 * S), wa.Bottom - surfH - (int)(8 * S));
            SaveConfig();
        }

        void ZoomBy(float factor)
        {
            Point anchor = new Point(Left + padL + spriteW / 2, Top + padTop + spriteH);
            cfg.Zoom = Math.Max(0.45f, Math.Min(2.0f, cfg.Zoom * factor));
            Relayout();
            Location = new Point(anchor.X - (padL + spriteW / 2), anchor.Y - (padTop + spriteH));
            SaveConfig();
            Render();
        }

        void ImportPet()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "Mochi 桌面精灵 (*.mochipet)|*.mochipet|所有文件 (*.*)|*.*";
                dlg.Title = "选择从 Mochi Studio 导出的角色";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        PetData p = PetData.Load(dlg.FileName);
                        File.Copy(dlg.FileName, Path.Combine(storeDir, "pet.mochipet"), true);
                        pet = p;
                        Relayout();
                        Say("你好，我是 " + pet.Name + "！");
                        SpawnHearts(4);
                        Render();
                    }
                    catch
                    {
                        MessageBox.Show("这个文件读取失败了，请重新从 Mochi Studio 导出。", "Mochi 桌面精灵");
                    }
                }
            }
        }

        // ---------- 互动 ----------
        void Say(string text)
        {
            bubble = text;
            bubbleUntil = t + 2.4;
        }

        void PickLine(string[] arr)
        {
            if (arr.Length > 0) Say(arr[rnd.Next(arr.Length)]);
        }

        void DoPet()
        {
            if (sleeping) { Wake(); return; }
            hopV = -420f * S;
            happyUntil = t + 1.1;
            SpawnHearts(3);
            PickLine(PetLines);
        }

        void DoFeed()
        {
            if (sleeping) Wake();
            eatUntil = t + 1.3;
            hopV = -160f * S;
            SpawnHearts(2);
            PickLine(FeedLines);
        }

        void DoPlay()
        {
            if (sleeping) Wake();
            hopV = -620f * S;
            happyUntil = t + 1.4;
            SpawnSparks(6);
            PickLine(PlayLines);
        }

        void ToggleSleep()
        {
            if (sleeping) Wake();
            else
            {
                sleeping = true;
                PickLine(SleepLines);
                nextZzz = t + 0.8;
                if (sleepEntry != null) sleepEntry.Text = "唤醒";
            }
        }

        void Wake()
        {
            sleeping = false;
            hopV = -220f * S;
            PickLine(WakeLines);
            if (sleepEntry != null) sleepEntry.Text = "睡觉";
        }

        void SpawnHearts(int n)
        {
            for (int i = 0; i < n; i++)
            {
                var p = new Particle();
                p.Kind = 0;
                p.X = (float)(padL + spriteW * (0.32 + rnd.NextDouble() * 0.36));
                p.Y = (float)(padTop + spriteH * (0.28 + rnd.NextDouble() * 0.18));
                p.VX = (float)((rnd.NextDouble() - 0.5) * 30 * S);
                p.VY = (float)(-55 * S - rnd.NextDouble() * 30 * S);
                p.Size = (float)(14 + rnd.NextDouble() * 8) * S;
                p.Life = 1.4f; p.Age = 0;
                particles.Add(p);
            }
        }

        void SpawnSparks(int n)
        {
            for (int i = 0; i < n; i++)
            {
                var p = new Particle();
                p.Kind = 1;
                p.X = (float)(padL + spriteW * (0.2 + rnd.NextDouble() * 0.6));
                p.Y = (float)(padTop + spriteH * (0.2 + rnd.NextDouble() * 0.4));
                p.VX = (float)((rnd.NextDouble() - 0.5) * 120 * S);
                p.VY = (float)(-90 * S - rnd.NextDouble() * 60 * S);
                p.Size = (float)(9 + rnd.NextDouble() * 6) * S;
                p.Life = 1.1f; p.Age = 0;
                particles.Add(p);
            }
        }

        // ---------- 每帧 ----------
        void OnTick(object sender, EventArgs e)
        {
            const float dt = 0.033f;
            t += dt;

            hopV += 2400f * S * dt;
            hopY += hopV * dt;
            if (hopY > 0)
            {
                hopY = 0;
                if (hopV > 260 * S) land = 0.9f;
                hopV = 0;
            }
            land *= (float)Math.Exp(-dt * 7);

            if (sleeping) bob = (float)Math.Sin(t * 0.9) * 1.6f * S;
            else bob = (float)Math.Sin(t * 1.6) * 3.2f * S;
            lean = (float)Math.Sin(t * 0.7) * 1.2f;

            if (!sleeping && t > nextBlink)
            {
                blinkUntil = t + 0.13;
                nextBlink = t + 2.2 + rnd.NextDouble() * 3.6;
            }

            if (sleeping && t > nextZzz)
            {
                var z = new Particle();
                z.Kind = 2;
                z.X = padL + spriteW * 0.64f;
                z.Y = padTop + spriteH * 0.22f;
                z.VX = 14 * S; z.VY = -26 * S;
                z.Size = 18 * S; z.Life = 2.2f; z.Age = 0;
                particles.Add(z);
                nextZzz = t + 1.5;
            }

            for (int i = particles.Count - 1; i >= 0; i--)
            {
                Particle p = particles[i];
                p.Age += dt;
                p.X += p.VX * dt;
                p.Y += p.VY * dt;
                if (p.Kind == 0) p.VY += 8 * S * dt;
                if (p.Kind == 2) p.VY += 6 * S * dt;
                if (p.Age >= p.Life) particles.RemoveAt(i);
            }

            if (!sleeping && particles.Count < 30 && rnd.NextDouble() < 0.0008) Say(IdleLines[rnd.Next(IdleLines.Length)]);

            UpdateTodoHover();

            Render();
        }

        void UpdateTodoHover()
        {
            if (todoPanel != null) { hoverStart = DateTime.MinValue; return; }
            if (petMenu != null) { hoverStart = DateTime.MinValue; return; }
            if (dragging) { hoverStart = DateTime.MinValue; return; }
            Point cp = PointToClient(Cursor.Position);
            if (!HitPet(cp.X, cp.Y))
            {
                hoverStart = DateTime.MinValue;
                return;
            }
            if (hoverStart == DateTime.MinValue) hoverStart = DateTime.UtcNow;
            if ((DateTime.UtcNow - hoverStart).TotalMilliseconds >= 1000)
            {
                hoverStart = DateTime.MinValue;
                OpenTodo();
            }
        }

        public void OpenTodo()
        {
            if (todos == null) return;
            if (todoPanel == null)
            {
                todoPanel = new TodoPanel(todos, this);
                todoPanel.Habits = habitsStore;
                todoPanel.OnTalk = OpenTalk;
                todoPanel.OnChanged = delegate { if (todoPanel != null) todoPanel.Reload(); };
                todoPanel.FormClosed += delegate { todoPanel = null; };
            }
            todoPanel.Reload();
            todoPanel.ShowNear(this);
            PetData.Log("panel shown visible=" + todoPanel.Visible + " at " + todoPanel.Left + "," + todoPanel.Top);
        }

        void OnTodoTick(object sender, EventArgs e)
        {
            if (todos == null) return;
            TodoItem due = todos.Tick(DateTime.UtcNow);
            if (due != null) RemindTodo(due);
            if (todoPanel != null) todoPanel.UpdateTimes();

            if (habitsStore != null)
            {
                Habit h = habitsStore.Tick(DateTime.UtcNow);
                if (h != null) RemindHabit(h);
            }

            ScheduleTick();
        }

        public void OpenTalk()
        {
            if (talk == null)
            {
                talk = new TalkWindow(todos, habitsStore,
                    delegate (string s) { Say(s); },
                    delegate { if (todoPanel != null) todoPanel.Reload(); });
                talk.FormClosed += delegate { talk = null; };
            }
            talk.ShowNear(this);
        }

        public void OpenSchedule()
        {
            if (sched == null) return;
            if (schedWin == null || schedWin.IsDisposed)
            {
                schedWin = new ScheduleWindow(sched);
                schedWin.FormClosed += delegate { schedWin = null; };
            }
            schedWin.ShowNear(this);
        }

        void ScheduleTick()
        {
            if (sched == null) return;
            DateTime now = DateTime.Now;
            int week = sched.CurrentWeek(now);
            int today = ScheduleStore.ToDay(now.DayOfWeek);
            foreach (Course co in sched.CoursesOn(today, week))
            {
                DateTime st = ScheduleStore.PeriodStart(co.Start, now);
                double mins = (st - now).TotalMinutes;
                string day = now.ToString("yyyyMMdd");
                string k10 = "10|" + co.Id + "|" + day;
                string k0 = "0|" + co.Id + "|" + day;
                if (mins <= 10 && mins > 0 && !schedNotified.Contains(k10))
                {
                    schedNotified.Add(k10);
                    Say("10 分钟后上「" + co.Name + "」" + (String.IsNullOrEmpty(co.Room) ? "" : " @" + co.Room));
                    hopV = -420f * S;
                    SpawnSparks(6);
                    try { SystemSounds.Asterisk.Play(); } catch { }
                    PetData.Log("class soon: " + co.Name);
                }
                else if (mins <= 0 && mins > -2 && !schedNotified.Contains(k0))
                {
                    schedNotified.Add(k0);
                    Say("上课啦，「" + co.Name + "」开始咯");
                    hopV = -560f * S;
                    SpawnSparks(10);
                    try { SystemSounds.Exclamation.Play(); } catch { }
                    PetData.Log("class start: " + co.Name);
                }
            }
        }

        void RemindHabit(Habit h)
        {
            string msg = h.Id == "water" ? "该喝水啦～ 去倒杯水吧" : "坐太久啦，起来活动一下～";
            Say(msg);
            hopV = -520f * S;
            happyUntil = t + 1.4;
            SpawnSparks(8);
            try { SystemSounds.Exclamation.Play(); } catch { }
            PetData.Log("habit due: " + h.Label);
            if (todoPanel != null) todoPanel.Reload();
        }

        void RemindTodo(TodoItem item)
        {
            string txt = item.Text ?? "";
            if (txt.Length > 12) txt = txt.Substring(0, 12) + "…";
            Say("时间到！「" + txt + "」完成了吗？");
            hopV = -560f * S;
            happyUntil = t + 1.6;
            SpawnSparks(10);
            try { SystemSounds.Exclamation.Play(); } catch { }
            PetData.Log("todo due: " + item.Text);
            if (todoPanel != null) todoPanel.Reload();
        }

        int FrameIndex()
        {
            int i;
            if (sleeping) { i = pet.IndexOf("sleep"); if (i >= 0) return i; }
            if (t < eatUntil) { i = pet.IndexOf("eat"); if (i >= 0) return i; }
            if (t < happyUntil) { i = pet.IndexOf("happy"); if (i >= 0) return i; }
            if (t < blinkUntil) { i = pet.IndexOf("blink"); if (i >= 0) return i; }
            i = pet.IndexOf("idle");
            return i >= 0 ? i : 0;
        }

        void Render()
        {
            if (gfx == null) return;
            gfx.ResetTransform();
            gfx.Clear(Color.Transparent);

            if (pet == null || pet.Frames.Count == 0)
            {
                DrawMissing();
                PushToScreen();
                return;
            }

            float stretch = hopY < -0.5f ? Math.Min(Math.Abs(hopV) * 0.00010f, 0.05f) : 0f;
            float sy = 1f + stretch - land * 0.08f;
            float sx = 1f - (sy - 1f) * 0.6f;
            float cx = padL + spriteW / 2f;
            float bottom = padTop + spriteH;

            GraphicsState st = gfx.Save();
            gfx.TranslateTransform(cx, bottom + hopY + bob);
            gfx.RotateTransform(lean);
            gfx.ScaleTransform(sx, sy);
            gfx.DrawImage(pet.Frames[FrameIndex()], -spriteW / 2f, -spriteH, spriteW, spriteH);
            gfx.Restore(st);

            foreach (Particle p in particles)
            {
                float k = 1f - Math.Min(1f, p.Age / p.Life);
                int alpha = (int)(255 * k * (p.Kind == 2 ? 0.85f : 1f));
                if (alpha <= 0) continue;
                if (p.Kind == 0) DrawHeart(p.X, p.Y, p.Size, alpha);
                else if (p.Kind == 1) DrawStar(p.X, p.Y, p.Size, alpha);
                else DrawZ(p.X, p.Y, p.Size, alpha);
            }

            if (!String.IsNullOrEmpty(bubble) && t < bubbleUntil) DrawBubble(bubble);
            PushToScreen();
        }

        void DrawMissing()
        {
            float cx = surfW / 2f, cy = surfH / 2f;
            using (var pen = new Pen(Color.FromArgb(180, 120, 128, 145), 2f))
            {
                pen.DashStyle = DashStyle.Dash;
                gfx.DrawEllipse(pen, cx - 60 * S, cy - 70 * S, 120 * S, 140 * S);
            }
            using (var f = new Font("Microsoft YaHei UI", 9.5f * S))
            using (var b = new SolidBrush(Color.FromArgb(220, 70, 78, 94)))
            {
                string s = "右键 → 导入角色";
                SizeF sz = gfx.MeasureString(s, f);
                gfx.DrawString(s, f, b, cx - sz.Width / 2, cy - sz.Height / 2);
            }
        }

        void DrawHeart(float x, float y, float size, int alpha)
        {
            float s = size;
            using (var path = new GraphicsPath())
            {
                path.AddBezier(x, y + s * 0.32f, x - s * 0.95f, y - s * 0.22f, x - s * 0.38f, y - s * 0.95f, x, y - s * 0.34f);
                path.AddBezier(x, y - s * 0.34f, x + s * 0.38f, y - s * 0.95f, x + s * 0.95f, y - s * 0.22f, x, y + s * 0.32f);
                path.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(alpha, 239, 143, 166)))
                    gfx.FillPath(b, path);
            }
        }

        void DrawStar(float x, float y, float size, int alpha)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                float r = (i % 2 == 0) ? size : size * 0.45f;
                pts[i] = new PointF(x + (float)Math.Cos(a) * r, y + (float)Math.Sin(a) * r);
            }
            using (var b = new SolidBrush(Color.FromArgb(alpha, 239, 196, 106)))
                gfx.FillPolygon(b, pts);
        }

        void DrawZ(float x, float y, float size, int alpha)
        {
            using (var f = new Font("Microsoft YaHei UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(Color.FromArgb(alpha, 150, 160, 180)))
            {
                gfx.DrawString("z", f, b, x, y);
            }
        }

        void DrawBubble(string text)
        {
            using (var f = new Font("Microsoft YaHei UI", 10.5f * S, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF sz = gfx.MeasureString(text, f);
                float padH = 12 * S, padV = 8 * S;
                float w = sz.Width + padH * 2;
                float h = sz.Height + padV * 2;
                float maxW = surfW - 16 * S;
                if (w > maxW) w = maxW;
                float cx = padL + spriteW / 2f;
                float x = cx - w / 2f;
                float y = 6 * S;
                if (x < 6 * S) x = 6 * S;
                if (x + w > surfW - 6 * S) x = surfW - 6 * S - w;
                RectangleF rect = new RectangleF(x, y, w, h);
                using (var path = RoundRect(rect, 12 * S))
                using (var fill = new SolidBrush(Color.FromArgb(244, 255, 255, 255)))
                using (var border = new Pen(Color.FromArgb(235, 226, 230, 240), 1.2f * S))
                {
                    gfx.FillPath(fill, path);
                    gfx.DrawPath(border, path);
                }
                float tx = rect.Left + (w - sz.Width) / 2;
                float ty = rect.Top + (h - sz.Height) / 2;
                using (var tbrush = new SolidBrush(Color.FromArgb(255, 58, 65, 80)))
                    gfx.DrawString(text, f, tbrush, tx, ty);

                float tx2 = Math.Max(rect.Left + 14 * S, Math.Min(rect.Right - 14 * S, cx));
                PointF[] tail = new PointF[3];
                tail[0] = new PointF(tx2 - 6 * S, rect.Bottom - 2);
                tail[1] = new PointF(tx2 + 6 * S, rect.Bottom - 2);
                tail[2] = new PointF(tx2, rect.Bottom + 8 * S);
                using (var fill = new SolidBrush(Color.FromArgb(244, 255, 255, 255)))
                    gfx.FillPolygon(fill, tail);
            }
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void PushToScreen()
        {
            if (memDc == IntPtr.Zero) return;
            IntPtr screen = GetDC(IntPtr.Zero);
            POINT src = new POINT(); src.X = 0; src.Y = 0;
            POINT dst = new POINT(); dst.X = Left; dst.Y = Top;
            SIZE size = new SIZE(); size.cx = surfW; size.cy = surfH;
            BLENDFUNCTION bf = new BLENDFUNCTION();
            bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;
            bool ok = UpdateLayeredWindow(Handle, screen, ref dst, ref size, memDc, ref src, 0, ref bf, 2);
            ReleaseDC(IntPtr.Zero, screen);
            renderCount++;
            if (renderCount == 40)
            {
                PetData.Log("ulw=" + ok + " vis=" + Visible + " loc=" + Left + "," + Top + " surf=" + surface.GetPixel(surfW / 2, padTop + spriteH / 2).ToString() + " err=" + Marshal.GetLastWin32Error());
            }
        }

        bool HitPet(int x, int y)
        {
            if (surface == null) return false;
            if (x < 0 || y < 0 || x >= surfW || y >= surfH) return false;
            return surface.GetPixel(x, y).A > 16;
        }

        // ---------- 鼠标 ----------
        protected override void WndProc(ref Message m)
        {
            if (WM_IMPORT != 0 && m.Msg == (int)WM_IMPORT)
            {
                ImportNewestDownload();
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                int sx = (short)(m.LParam.ToInt32() & 0xFFFF);
                int sy = (short)((m.LParam.ToInt32() >> 16) & 0xFFFF);
                Point p = PointToClient(new Point(sx, sy));
                m.Result = (IntPtr)(HitPet(p.X, p.Y) ? HTCLIENT : HTTRANSPARENT);
                return;
            }
            if (m.Msg == WM_LBUTTONDOWN)
            {
                dragging = true;
                moved = false;
                dragStart = Cursor.Position;
                winStart = Location;
                SetCapture(Handle);
                return;
            }
            if (m.Msg == WM_MOUSEMOVE && dragging)
            {
                Point cur = Cursor.Position;
                int dx = cur.X - dragStart.X;
                int dy = cur.Y - dragStart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 6) moved = true;
                if (moved) Location = new Point(winStart.X + dx, winStart.Y + dy);
                return;
            }
            if (m.Msg == WM_LBUTTONUP)
            {
                if (dragging)
                {
                    dragging = false;
                    ReleaseCapture();
                    if (moved) SaveConfig();
                    else
                    {
                        int now = Environment.TickCount;
                        if (now - lastClick < 380) { ToggleSleep(); lastClick = 0; }
                        else { DoPet(); lastClick = now; }
                    }
                }
                return;
            }
            if (m.Msg == WM_RBUTTONUP)
            {
                ShowMenu();
                return;
            }
            base.WndProc(ref m);
        }

        public string PetName { get { return pet == null ? "" : pet.Name; } }
        public int FrameCount { get { return pet == null ? 0 : pet.Frames.Count; } }

        public static void BroadcastImport()
        {
            if (WM_IMPORT != 0) PostMessage((IntPtr)0xFFFF, WM_IMPORT, IntPtr.Zero, IntPtr.Zero);
        }

        public void RequestImportSoon()
        {
            Timer t2 = new Timer();
            t2.Interval = 900;
            t2.Tick += delegate { t2.Stop(); t2.Dispose(); ImportNewestDownload(); };
            t2.Start();
        }

        public void ApplyPet(PetData p, string rawJson)
        {
            if (p == null || p.Frames.Count == 0) return;
            pet = p;
            try { File.WriteAllText(Path.Combine(storeDir, "pet.mochipet"), rawJson, Encoding.UTF8); } catch { }
            sleeping = false;
            if (sleepEntry != null) sleepEntry.Text = "睡觉";
            Relayout();
            SpawnHearts(3);
            Say("换好啦，" + p.Name);
            Render();
            PetData.Log("pet applied: " + p.Name + " (" + p.Frames.Count + " frames)");
        }

        void ImportNewestDownload()
        {
            importTries = 0;
            PetData.Log("import scan dir=" + (KnownFolders.Downloads() ?? "<null>") + " env=" + (Environment.GetEnvironmentVariable("MOCHI_IMPORT_DIR") ?? "<null>"));
            if (importTimer == null)
            {
                importTimer = new Timer();
                importTimer.Interval = 400;
                importTimer.Tick += ImportTick;
            }
            importTimer.Start();
            ImportTick(null, EventArgs.Empty);
        }

        void ImportTick(object sender, EventArgs e)
        {
            importTries++;
            string path = NewestDownload();
            if (path != null)
            {
                try
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    PetData p = PetData.Parse(json);
                    ApplyPet(p, json);
                    importTimer.Stop();
                    return;
                }
                catch (IOException)
                {
                }
                catch (Exception ex)
                {
                    PetData.Log("import error: " + ex.Message);
                }
            }
            if (importTries >= 15)
            {
                importTimer.Stop();
                Say("没有找到刚下载的角色文件");
                PetData.Log("import: no fresh .mochipet found");
            }
        }

        static string NewestDownload()
        {
            string dir = KnownFolders.Downloads();
            if (dir == null) return null;
            try
            {
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                foreach (string f in Directory.GetFiles(dir, "*.mochipet"))
                {
                    DateTime ft = File.GetLastWriteTimeUtc(f);
                    if (ft > bestTime) { bestTime = ft; best = f; }
                }
                if (best == null) return null;
                if (DateTime.UtcNow - bestTime > TimeSpan.FromMinutes(30)) return null;
                return best;
            }
            catch { return null; }
        }

        void ShowMenu()
        {
            if (sleepEntry != null) sleepEntry.Text = sleeping ? "唤醒" : "睡觉";
            try
            {
                if (petMenu != null) petMenu.Close();
                petMenu = new PetMenuForm(menuEntries);
                petMenu.FormClosed += delegate { petMenu = null; };
                petMenu.ShowAt(Cursor.Position);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveConfig();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (timer != null) timer.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
            }
            DestroySurface();
            if (bridge != null) { bridge.Stop(); bridge = null; }
            if (todoTimer != null) { todoTimer.Stop(); todoTimer.Dispose(); }
            if (todoPanel != null) { todoPanel.Close(); todoPanel = null; }
            if (talk != null) { talk.Close(); talk = null; }
            if (schedWin != null) { schedWin.Close(); schedWin = null; }
            if (petMenu != null) { petMenu.Close(); petMenu = null; }
            if (importTimer != null) { importTimer.Stop(); importTimer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
