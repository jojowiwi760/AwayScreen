using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

namespace AwayScreenDesktop
{
    internal static class NativeMethods
    {
        [DllImport("shell32.dll", SetLastError = true)]
        public static extern void SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string AppID);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr LoadLibrary(string lpFileName);

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;
        public const int WM_HOTKEY = 0x0312;

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;
    }

    public class StatusItem
    {
        public string id { get; set; }
        public string icon { get; set; }
        public string svgKey { get; set; }
        public string badge { get; set; }
        public string main { get; set; }
        public string sub { get; set; }
        public string theme { get; set; }
        public int countdownMinutes { get; set; }
        public string bgMedia { get; set; }
        public string bgMediaType { get; set; }
        public bool enabled { get; set; }
    }

    public class AppSettings
    {
        public bool oneClickMode { get; set; }
        public string defaultStatusId { get; set; }
        public string hotkey { get; set; }
        public bool showTimer { get; set; }
        public bool multiMonitor { get; set; }
        public bool drift { get; set; }
        public bool exitOnClick { get; set; }
        public bool autoStart { get; set; }
        public List<StatusItem> statuses { get; set; }
    }

    internal static class Program
    {
        private const string AppId = "AwayScreen.ToiletMonitor.1";
        private const string MutexName = "Local\\AwayScreen_SingleInstance_Mutex_v1";
        internal const string PipeName = "AwayScreen_IPC_Pipe_v1";

        [STAThread]
        private static void Main(string[] args)
        {
            try { NativeMethods.SetCurrentProcessExplicitAppUserModelID(AppId); } catch { }

            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedAssembly;
            EnsureNativeWebView2Loader();

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalRunningInstance("ACTIVATE");
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (AwayAppContext ctx = new AwayAppContext(args))
                {
                    Application.Run(ctx);
                }
            }
        }

        private static void SignalRunningInstance(string command)
        {
            try
            {
                using (NamedPipeClientStream client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    client.Connect(1200);
                    byte[] data = Encoding.UTF8.GetBytes(command);
                    client.Write(data, 0, data.Length);
                    client.Flush();
                }
            }
            catch { }
        }

        private static Assembly ResolveEmbeddedAssembly(object sender, ResolveEventArgs args)
        {
            string shortName = new AssemblyName(args.Name).Name + ".dll";
            Assembly self = Assembly.GetExecutingAssembly();
            string[] names = self.GetManifestResourceNames();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].EndsWith(shortName, StringComparison.OrdinalIgnoreCase))
                {
                    using (Stream stream = self.GetManifestResourceStream(names[i]))
                    {
                        if (stream == null) return null;
                        byte[] bytes = new byte[stream.Length];
                        stream.Read(bytes, 0, bytes.Length);
                        return Assembly.Load(bytes);
                    }
                }
            }
            return null;
        }

        private static void EnsureNativeWebView2Loader()
        {
            try
            {
                string archFolder = Environment.Is64BitProcess ? "x64" : "x86";
                string targetDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AwayScreen", "native", archFolder);
                Directory.CreateDirectory(targetDir);
                string targetDll = Path.Combine(targetDir, "WebView2Loader.dll");

                if (!File.Exists(targetDll))
                {
                    Assembly self = Assembly.GetExecutingAssembly();
                    string[] names = self.GetManifestResourceNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (names[i].EndsWith("WebView2Loader.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            using (Stream stream = self.GetManifestResourceStream(names[i]))
                            {
                                if (stream != null)
                                {
                                    using (FileStream fs = File.Create(targetDll))
                                    {
                                        stream.CopyTo(fs);
                                    }
                                }
                            }
                            break;
                        }
                    }
                }

                if (File.Exists(targetDll))
                {
                    NativeMethods.LoadLibrary(targetDll);
                }
            }
            catch { }
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action HotkeyPressed;
        private const int HotkeyId = 0x5A01;
        private bool registered = false;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        public void Register(string hotkeyText)
        {
            Unregister();
            if (string.IsNullOrEmpty(hotkeyText) || hotkeyText == "None") return;

            uint mods = NativeMethods.MOD_NOREPEAT;
            uint vk = 0;
            string[] parts = hotkeyText.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim().ToUpperInvariant();
                if (p == "CTRL" || p == "CONTROL") mods |= NativeMethods.MOD_CONTROL;
                else if (p == "ALT") mods |= NativeMethods.MOD_ALT;
                else if (p == "SHIFT") mods |= NativeMethods.MOD_SHIFT;
                else if (p == "SPACE") vk = (uint)Keys.Space;
                else if (p.StartsWith("F") && p.Length <= 3)
                {
                    int fn;
                    if (int.TryParse(p.Substring(1), out fn) && fn >= 1 && fn <= 12)
                    {
                        vk = (uint)(Keys.F1 + (fn - 1));
                    }
                }
                else if (p.Length == 1 && ((p[0] >= 'A' && p[0] <= 'Z') || (p[0] >= '0' && p[0] <= '9')))
                {
                    vk = (uint)p[0];
                }
                else
                {
                    try { vk = (uint)(Keys)Enum.Parse(typeof(Keys), p, true); } catch { }
                }
            }

            if (vk != 0)
            {
                registered = NativeMethods.RegisterHotKey(this.Handle, HotkeyId, mods, vk);
            }
        }

        public void Unregister()
        {
            if (registered)
            {
                NativeMethods.UnregisterHotKey(this.Handle, HotkeyId);
                registered = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                if (HotkeyPressed != null) HotkeyPressed();
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Unregister();
            DestroyHandle();
        }
    }

    internal sealed class AwayAppContext : ApplicationContext
    {
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly string dataDir;
        private readonly string mediaDir;
        private readonly string settingsPath;
        private readonly string webUserDataDir;
        private readonly Icon appIcon;
        private readonly NotifyIcon trayIcon;
        private readonly ContextMenuStrip trayMenu;
        private readonly HotkeyWindow hotkeyWindow;
        private readonly System.Threading.Thread pipeThread;
        private readonly SynchronizationContext uiSync;

        private AppSettings settings;
        private bool hasWebView2;
        private CoreWebView2Environment sharedEnv;

        private Form quickMenuForm;
        private WebView2 quickMenuWeb;
        private Form settingsForm;
        private WebView2 settingsWeb;
        private readonly List<Form> awayForms = new List<Form>();
        private readonly List<WebView2> awayWebs = new List<WebView2>();
        private Dictionary<string, object> activeAwayState;
        private string pendingEditStatusId;
        private bool exiting = false;

        public AwayAppContext(string[] args)
        {
            uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AwayScreen");
            Directory.CreateDirectory(dataDir);
            mediaDir = Path.Combine(dataDir, "media");
            Directory.CreateDirectory(mediaDir);
            settingsPath = Path.Combine(dataDir, "settings.json");

            webUserDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AwayScreen", "WebView2");
            Directory.CreateDirectory(webUserDataDir);

            appIcon = LoadAppIcon();
            settings = LoadSettings();
            hasWebView2 = CheckWebView2Available();

            trayMenu = new ContextMenuStrip();
            trayIcon = new NotifyIcon();
            trayIcon.Icon = appIcon;
            trayIcon.Text = "暫離螢幕保護程式";
            trayIcon.Visible = true;
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.MouseClick += TrayIcon_MouseClick;
            RebuildTrayMenu();

            hotkeyWindow = new HotkeyWindow();
            hotkeyWindow.HotkeyPressed += delegate { OnActivateRequested(); };
            hotkeyWindow.Register(settings.hotkey);

            pipeThread = new Thread(PipeListenLoop);
            pipeThread.IsBackground = true;
            pipeThread.Start();

            bool startSilent = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--tray", StringComparison.OrdinalIgnoreCase))
                    {
                        startSilent = true;
                    }
                }
            }

            if (!hasWebView2)
            {
                PromptMissingWebView2Once();
            }

            if (!startSilent)
            {
                OnActivateRequested();
            }
        }

        private Icon LoadAppIcon()
        {
            try
            {
                Assembly self = Assembly.GetExecutingAssembly();
                string[] names = self.GetManifestResourceNames();
                for (int i = 0; i < names.Length; i++)
                {
                    if (names[i].EndsWith("app.ico", StringComparison.OrdinalIgnoreCase))
                    {
                        using (Stream s = self.GetManifestResourceStream(names[i]))
                        {
                            if (s != null) return new Icon(s);
                        }
                    }
                }
            }
            catch { }
            return SystemIcons.Information;
        }

        private string LoadEmbeddedHtml(string fileName)
        {
            Assembly self = Assembly.GetExecutingAssembly();
            string[] names = self.GetManifestResourceNames();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
                {
                    using (Stream s = self.GetManifestResourceStream(names[i]))
                    using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    {
                        return sr.ReadToEnd();
                    }
                }
            }
            return "<html><body><h1>UI Resource Missing</h1></body></html>";
        }

        private bool CheckWebView2Available()
        {
            try
            {
                string ver = CoreWebView2Environment.GetAvailableBrowserVersionString();
                return !string.IsNullOrEmpty(ver);
            }
            catch
            {
                return false;
            }
        }

        private void PromptMissingWebView2Once()
        {
            DialogResult res = MessageBox.Show(
                "偵測到系統尚未安裝 Microsoft Edge WebView2 Runtime。\n\n" +
                "點擊「是」開啟官方下載頁面以獲得完整介面；\n" +
                "點擊「否」將使用內建原生雙螢幕模式繼續運作。",
                "缺少 WebView2 元件",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (res == DialogResult.Yes)
            {
                try { Process.Start("https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section"); } catch { }
            }
        }

        private AppSettings CreateDefaultSettings()
        {
            AppSettings def = new AppSettings();
            def.oneClickMode = false;
            def.defaultStatusId = "restroom";
            def.hotkey = "Ctrl+Alt+L";
            def.showTimer = false;
            def.multiMonitor = true;
            def.drift = true;
            def.exitOnClick = true;
            def.autoStart = false;
            def.statuses = new List<StatusItem>
            {
                new StatusItem { id = "restroom", icon = "🚻", svgKey = "restroom", badge = "暫離中", main = "上廁所", sub = "馬上回來，有事請稍候或傳訊息給我", theme = "yellow", countdownMinutes = 5, enabled = true },
                new StatusItem { id = "meal",     icon = "🍱", svgKey = "",         badge = "用餐中", main = "去吃飯", sub = "用餐後返回工位，急事請傳訊息", theme = "yellow", countdownMinutes = 60, enabled = true },
                new StatusItem { id = "pantry",   icon = "☕", svgKey = "cup",      badge = "暫離中", main = "茶水間", sub = "裝水／泡咖啡，馬上回來", theme = "green", countdownMinutes = 5, enabled = true },
                new StatusItem { id = "meeting",  icon = "📋", svgKey = "phone",    badge = "會議中", main = "開會中", sub = "正在開會，結束後立即回覆訊息", theme = "blue", countdownMinutes = 30, enabled = true },
                new StatusItem { id = "discuss",  icon = "💬", svgKey = "",         badge = "暫離中", main = "討論事情", sub = "在同事座位／會議區討論，馬上回來", theme = "blue", countdownMinutes = 15, enabled = true },
                new StatusItem { id = "away",     icon = "🚶", svgKey = "",         badge = "暫離中", main = "暫時離開", sub = "馬上回來，有事請稍候或傳訊息給我", theme = "yellow", countdownMinutes = 0, enabled = true },
                new StatusItem { id = "offwork",  icon = "🏠", svgKey = "",         badge = "已結束工作", main = "已下班", sub = "今日工作已結束，有事請明天再聯絡", theme = "light", countdownMinutes = 0, enabled = true },
                new StatusItem { id = "water",    icon = "🥤", svgKey = "cup",      badge = "暫離中", main = "裝水 / 咖啡", sub = "喝口水馬上回工位", theme = "yellow", countdownMinutes = 5, enabled = false },
                new StatusItem { id = "phone",    icon = "📞", svgKey = "phone",    badge = "通話中", main = "講電話 / 開會", sub = "暫時離開座位，急事請傳訊息", theme = "blue", countdownMinutes = 15, enabled = false }
            };
            return def;
        }

        private AppSettings LoadSettings()
        {
            try
            {
                if (File.Exists(settingsPath))
                {
                    string raw = File.ReadAllText(settingsPath, Encoding.UTF8);
                    AppSettings loaded = json.Deserialize<AppSettings>(raw);
                    if (loaded != null && loaded.statuses != null && loaded.statuses.Count > 0)
                    {
                        return loaded;
                    }
                }
            }
            catch { }
            AppSettings def = CreateDefaultSettings();
            SaveSettings(def);
            return def;
        }

        private void SaveSettings(AppSettings s)
        {
            try
            {
                string raw = json.Serialize(s);
                File.WriteAllText(settingsPath, raw, Encoding.UTF8);
            }
            catch { }
        }

        private void ApplyAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        key.SetValue("AwayScreen", "\"" + Application.ExecutablePath + "\" --tray");
                    }
                    else
                    {
                        key.DeleteValue("AwayScreen", false);
                    }
                }
            }
            catch { }
        }

        private void RebuildTrayMenu()
        {
            trayMenu.Items.Clear();
            if (settings.statuses != null)
            {
                for (int i = 0; i < settings.statuses.Count; i++)
                {
                    StatusItem item = settings.statuses[i];
                    if (!item.enabled) continue;
                    string capturedId = item.id;
                    ToolStripMenuItem mi = new ToolStripMenuItem((item.icon ?? "") + " " + item.main);
                    mi.Click += delegate { StartAwayById(capturedId); };
                    trayMenu.Items.Add(mi);
                }
            }
            trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem menuOpen = new ToolStripMenuItem("開啟快速選單");
            menuOpen.Click += delegate { ShowQuickMenu(); };
            trayMenu.Items.Add(menuOpen);

            ToolStripMenuItem menuSettings = new ToolStripMenuItem("詳細設定...");
            menuSettings.Click += delegate { ShowSettingsWindow(null); };
            trayMenu.Items.Add(menuSettings);

            trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem menuExit = new ToolStripMenuItem("結束程式");
            menuExit.Click += delegate { QuitApplication(); };
            trayMenu.Items.Add(menuExit);
        }

        private void TrayIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                OnActivateRequested();
            }
        }

        private void PipeListenLoop()
        {
            while (!exiting)
            {
                try
                {
                    using (NamedPipeServerStream server = new NamedPipeServerStream(Program.PipeName, PipeDirection.In))
                    {
                        server.WaitForConnection();
                        byte[] buf = new byte[128];
                        int read = server.Read(buf, 0, buf.Length);
                        string cmd = Encoding.UTF8.GetString(buf, 0, read).Trim();
                        if (cmd == "ACTIVATE")
                        {
                            uiSync.Post(delegate { OnActivateRequested(); }, null);
                        }
                    }
                }
                catch
                {
                    Thread.Sleep(200);
                }
            }
        }

        private void OnActivateRequested()
        {
            if (awayForms.Count > 0)
            {
                ExitAwayMode();
                return;
            }

            if (settings.oneClickMode)
            {
                StartAwayById(settings.defaultStatusId);
            }
            else
            {
                ShowQuickMenu();
            }
        }

        private async System.Threading.Tasks.Task<CoreWebView2Environment> GetEnvAsync()
        {
            if (sharedEnv == null)
            {
                sharedEnv = await CoreWebView2Environment.CreateAsync(null, webUserDataDir);
            }
            return sharedEnv;
        }

        private async void ShowQuickMenu()
        {
            if (!hasWebView2)
            {
                StartAwayById(settings.defaultStatusId);
                return;
            }

            if (quickMenuForm != null && !quickMenuForm.IsDisposed)
            {
                PositionQuickMenu(quickMenuForm);
                quickMenuForm.Show();
                quickMenuForm.Activate();
                PostMessageToWeb(quickMenuWeb, new { type = "SYNC_SETTINGS", payload = settings });
                return;
            }

            quickMenuForm = new Form();
            quickMenuForm.Text = "暫離快速選單";
            quickMenuForm.FormBorderStyle = FormBorderStyle.None;
            quickMenuForm.StartPosition = FormStartPosition.Manual;
            quickMenuForm.Size = new Size(370, 440);
            quickMenuForm.TopMost = true;
            quickMenuForm.ShowInTaskbar = false;
            quickMenuForm.Icon = appIcon;
            quickMenuForm.Deactivate += delegate
            {
                if (quickMenuForm != null && !quickMenuForm.IsDisposed && quickMenuForm.Visible)
                {
                    quickMenuForm.Hide();
                }
            };
            PositionQuickMenu(quickMenuForm);

            quickMenuWeb = new WebView2();
            quickMenuWeb.Dock = DockStyle.Fill;
            quickMenuWeb.DefaultBackgroundColor = Color.FromArgb(18, 21, 28);
            quickMenuForm.Controls.Add(quickMenuWeb);
            quickMenuForm.Show();
            quickMenuForm.Activate();

            CoreWebView2Environment env = await GetEnvAsync();
            await quickMenuWeb.EnsureCoreWebView2Async(env);
            quickMenuWeb.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            quickMenuWeb.CoreWebView2.Settings.AreDevToolsEnabled = false;
            quickMenuWeb.CoreWebView2.WebMessageReceived += QuickMenu_WebMessageReceived;
            quickMenuWeb.NavigateToString(LoadEmbeddedHtml("quickmenu.html"));
        }

        private void PositionQuickMenu(Form f)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - f.Width - 16;
            int y = wa.Bottom - f.Height - 16;
            f.Location = new Point(Math.Max(wa.Left, x), Math.Max(wa.Top, y));
        }

        private void QuickMenu_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                Dictionary<string, object> msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
                if (msg == null || !msg.ContainsKey("type")) return;
                string type = Convert.ToString(msg["type"]);

                if (type == "MENU_READY")
                {
                    PostMessageToWeb(quickMenuWeb, new { type = "SYNC_SETTINGS", payload = settings });
                }
                else if (type == "HIDE_MENU")
                {
                    if (quickMenuForm != null && !quickMenuForm.IsDisposed) quickMenuForm.Hide();
                }
                else if (type == "OPEN_SETTINGS")
                {
                    if (quickMenuForm != null && !quickMenuForm.IsDisposed) quickMenuForm.Hide();
                    string editId = msg.ContainsKey("editStatusId") ? Convert.ToString(msg["editStatusId"]) : null;
                    ShowSettingsWindow(editId);
                }
                else if (type == "SET_ONE_CLICK")
                {
                    string sid = msg.ContainsKey("statusId") ? Convert.ToString(msg["statusId"]) : settings.defaultStatusId;
                    bool enable = msg.ContainsKey("enable") && Convert.ToBoolean(msg["enable"]);
                    settings.oneClickMode = enable;
                    if (enable && !string.IsNullOrEmpty(sid)) settings.defaultStatusId = sid;
                    SaveSettings(settings);
                    RebuildTrayMenu();
                    PostMessageToWeb(quickMenuWeb, new { type = "SYNC_SETTINGS", payload = settings });
                }
                else if (type == "DELETE_STATUS")
                {
                    string sid = msg.ContainsKey("statusId") ? Convert.ToString(msg["statusId"]) : "";
                    if (settings.statuses != null && settings.statuses.Count > 1)
                    {
                        for (int i = settings.statuses.Count - 1; i >= 0; i--)
                        {
                            if (settings.statuses[i].id == sid) settings.statuses.RemoveAt(i);
                        }
                        if (settings.defaultStatusId == sid && settings.statuses.Count > 0)
                        {
                            settings.defaultStatusId = settings.statuses[0].id;
                        }
                        SaveSettings(settings);
                        RebuildTrayMenu();
                        PostMessageToWeb(quickMenuWeb, new { type = "SYNC_SETTINGS", payload = settings });
                    }
                }
                else if (type == "REORDER_STATUSES")
                {
                    object[] ord = msg.ContainsKey("order") ? (msg["order"] as object[]) : null;
                    if (ord == null && msg.ContainsKey("order") && msg["order"] is System.Collections.ArrayList)
                    {
                        ord = ((System.Collections.ArrayList)msg["order"]).ToArray();
                    }
                    if (ord != null && settings.statuses != null)
                    {
                        List<StatusItem> reordered = new List<StatusItem>();
                        for (int i = 0; i < ord.Length; i++)
                        {
                            string id = Convert.ToString(ord[i]);
                            for (int j = 0; j < settings.statuses.Count; j++)
                            {
                                if (settings.statuses[j].id == id && !reordered.Contains(settings.statuses[j]))
                                {
                                    reordered.Add(settings.statuses[j]);
                                }
                            }
                        }
                        for (int j = 0; j < settings.statuses.Count; j++)
                        {
                            if (!reordered.Contains(settings.statuses[j])) reordered.Add(settings.statuses[j]);
                        }
                        settings.statuses = reordered;
                        SaveSettings(settings);
                        RebuildTrayMenu();
                    }
                }
                else if (type == "START_AWAY")
                {
                    string sid = msg.ContainsKey("statusId") ? Convert.ToString(msg["statusId"]) : settings.defaultStatusId;
                    if (quickMenuForm != null && !quickMenuForm.IsDisposed) quickMenuForm.Hide();
                    StartAwayById(sid);
                }
                else if (type == "START_CUSTOM_AWAY")
                {
                    if (quickMenuForm != null && !quickMenuForm.IsDisposed) quickMenuForm.Hide();
                    Dictionary<string, object> p = msg["payload"] as Dictionary<string, object>;
                    StatusItem custom = new StatusItem
                    {
                        id = "custom",
                        icon = p != null && p.ContainsKey("icon") ? Convert.ToString(p["icon"]) : "✏️",
                        svgKey = "",
                        badge = p != null && p.ContainsKey("badge") ? Convert.ToString(p["badge"]) : "暫離中",
                        main = p != null && p.ContainsKey("main") ? Convert.ToString(p["main"]) : "暫時離開",
                        sub = p != null && p.ContainsKey("sub") ? Convert.ToString(p["sub"]) : "馬上回來",
                        theme = "yellow",
                        countdownMinutes = p != null && p.ContainsKey("countdownMinutes") ? Convert.ToInt32(p["countdownMinutes"]) : 0,
                        enabled = true
                    };
                    LaunchAwayScreens(custom);
                }
            }
            catch { }
        }

        private async void ShowSettingsWindow(string editStatusId)
        {
            pendingEditStatusId = editStatusId;
            if (!hasWebView2)
            {
                MessageBox.Show("WebView2 Runtime 尚未安裝，無法開啟圖形設定頁面。設定檔位於：\n" + settingsPath, "提示");
                return;
            }

            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Show();
                if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
                settingsForm.Activate();
                PostMessageToWeb(settingsWeb, new { type = "SYNC_SETTINGS", payload = settings, editStatusId = pendingEditStatusId });
                pendingEditStatusId = null;
                return;
            }

            settingsForm = new Form();
            settingsForm.Text = "暫離螢幕保護程式｜詳細設定";
            settingsForm.Size = new Size(920, 680);
            settingsForm.MinimumSize = new Size(720, 520);
            settingsForm.StartPosition = FormStartPosition.CenterScreen;
            settingsForm.BackColor = Color.FromArgb(15, 17, 21);
            settingsForm.Icon = appIcon;

            settingsWeb = new WebView2();
            settingsWeb.Dock = DockStyle.Fill;
            settingsWeb.DefaultBackgroundColor = Color.FromArgb(15, 17, 21);
            settingsForm.Controls.Add(settingsWeb);
            settingsForm.Show();

            CoreWebView2Environment env = await GetEnvAsync();
            await settingsWeb.EnsureCoreWebView2Async(env);
            settingsWeb.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            settingsWeb.CoreWebView2.Settings.AreDevToolsEnabled = false;
            settingsWeb.CoreWebView2.WebMessageReceived += Settings_WebMessageReceived;
            settingsWeb.NavigateToString(LoadEmbeddedHtml("settings.html"));
        }

        private void Settings_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                Dictionary<string, object> msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
                if (msg == null || !msg.ContainsKey("type")) return;
                string type = Convert.ToString(msg["type"]);

                if (type == "SETTINGS_READY")
                {
                    PostMessageToWeb(settingsWeb, new { type = "SYNC_SETTINGS", payload = settings, editStatusId = pendingEditStatusId });
                    pendingEditStatusId = null;
                }
                else if (type == "PICK_BACKGROUND")
                {
                    PickBackgroundMedia();
                }
                else if (type == "SAVE_SETTINGS")
                {
                    string payloadJson = json.Serialize(msg["payload"]);
                    AppSettings updated = json.Deserialize<AppSettings>(payloadJson);
                    if (updated != null && updated.statuses != null && updated.statuses.Count > 0)
                    {
                        settings = updated;
                        SaveSettings(settings);
                        ApplyAutoStart(settings.autoStart);
                        hotkeyWindow.Register(settings.hotkey);
                        RebuildTrayMenu();
                        if (quickMenuWeb != null && !quickMenuForm.IsDisposed)
                        {
                            PostMessageToWeb(quickMenuWeb, new { type = "SYNC_SETTINGS", payload = settings });
                        }
                    }
                    bool launchAfter = msg.ContainsKey("launchAfter") && Convert.ToBoolean(msg["launchAfter"]);
                    if (launchAfter)
                    {
                        settingsForm.Hide();
                        StartAwayById(settings.defaultStatusId);
                    }
                }
                else if (type == "CREATE_SHORTCUT")
                {
                    string target = msg.ContainsKey("target") ? Convert.ToString(msg["target"]) : "desktop";
                    string resultMsg = CreateShortcut(target);
                    PostMessageToWeb(settingsWeb, new { type = "TOAST", text = resultMsg });
                }
                else if (type == "OPEN_DATA_DIR")
                {
                    try { Process.Start("explorer.exe", dataDir); } catch { }
                }
            }
            catch { }
        }

        private void PickBackgroundMedia()
        {
            try
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "選擇暫離背景圖片或影片";
                    dlg.Filter = "支援的圖片與影片|*.mp4;*.webm;*.mov;*.m4v;*.gif;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.svg|影片檔案|*.mp4;*.webm;*.mov;*.m4v|圖片檔案|*.gif;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.svg|所有檔案|*.*";
                    if (dlg.ShowDialog(settingsForm) == DialogResult.OK && File.Exists(dlg.FileName))
                    {
                        string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                        string mediaType = (ext == ".mp4" || ext == ".webm" || ext == ".mov" || ext == ".m4v" || ext == ".ogv") ? "video" : "image";
                        string safeName = "bg_" + DateTime.Now.ToString("yyyyMMdd_HHmmssfff") + ext;
                        string destPath = Path.Combine(mediaDir, safeName);
                        File.Copy(dlg.FileName, destPath, true);
                        PostMessageToWeb(settingsWeb, new { type = "BACKGROUND_PICKED", fileName = safeName, mediaType = mediaType });
                    }
                }
            }
            catch { }
        }

        private string CreateShortcut(string target)
        {
            try
            {
                string folder = target == "startmenu"
                    ? Environment.GetFolderPath(Environment.SpecialFolder.Programs)
                    : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkPath = Path.Combine(folder, "暫離螢幕保護.lnk");

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { Application.ExecutablePath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { Application.ExecutablePath + ",0" });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "一鍵暫離螢幕保護程式" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);

                return target == "startmenu" ? "已建立開始功能表捷徑！" : "已建立桌面捷徑！";
            }
            catch
            {
                return "建立捷徑失敗，請手動右鍵程式建立捷徑";
            }
        }

        private void StartAwayById(string statusId)
        {
            StatusItem found = null;
            if (settings.statuses != null)
            {
                for (int i = 0; i < settings.statuses.Count; i++)
                {
                    if (settings.statuses[i].id == statusId)
                    {
                        found = settings.statuses[i];
                        break;
                    }
                }
                if (found == null && settings.statuses.Count > 0) found = settings.statuses[0];
            }
            if (found != null)
            {
                LaunchAwayScreens(found);
            }
        }

        private async void LaunchAwayScreens(StatusItem item)
        {
            ExitAwayMode();

            try { NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS | NativeMethods.ES_DISPLAY_REQUIRED); } catch { }

            long nowMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            activeAwayState = new Dictionary<string, object>();
            activeAwayState["id"] = item.id;
            activeAwayState["badge"] = item.badge;
            activeAwayState["main"] = item.main;
            activeAwayState["sub"] = item.sub;
            activeAwayState["icon"] = item.icon;
            activeAwayState["svgKey"] = item.svgKey;
            activeAwayState["theme"] = string.IsNullOrEmpty(item.theme) ? "yellow" : item.theme;
            activeAwayState["drift"] = settings.drift;
            activeAwayState["exitOnClick"] = settings.exitOnClick;
            activeAwayState["showTimer"] = settings.showTimer;
            activeAwayState["countdownMinutes"] = item.countdownMinutes;
            activeAwayState["bgMedia"] = item.bgMedia ?? "";
            activeAwayState["bgMediaType"] = item.bgMediaType ?? "";
            activeAwayState["mediaBaseUrl"] = "https://awaymedia.local/";
            activeAwayState["startTime"] = nowMs;
            activeAwayState["statuses"] = settings.statuses;

            Screen[] screens = settings.multiMonitor ? Screen.AllScreens : new Screen[] { Screen.PrimaryScreen };

            if (!hasWebView2)
            {
                LaunchNativeFallbackScreens(screens, item);
                return;
            }

            string awayHtml = LoadEmbeddedHtml("away.html");
            CoreWebView2Environment env = await GetEnvAsync();

            for (int i = 0; i < screens.Length; i++)
            {
                Screen scr = screens[i];
                Form f = new Form();
                f.Text = "暫離中";
                f.StartPosition = FormStartPosition.Manual;
                f.Bounds = scr.Bounds;
                f.FormBorderStyle = FormBorderStyle.None;
                f.BackColor = Color.FromArgb(15, 17, 21);
                f.TopMost = true;
                f.ShowInTaskbar = false;
                f.Icon = appIcon;

                WebView2 wv = new WebView2();
                wv.Dock = DockStyle.Fill;
                wv.DefaultBackgroundColor = Color.FromArgb(15, 17, 21);
                f.Controls.Add(wv);

                awayForms.Add(f);
                awayWebs.Add(wv);
                f.Show();
                f.Activate();

                await wv.EnsureCoreWebView2Async(env);
                wv.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                wv.CoreWebView2.Settings.AreDevToolsEnabled = false;
                wv.CoreWebView2.SetVirtualHostNameToFolderMapping("awaymedia.local", mediaDir, CoreWebView2HostResourceAccessKind.Allow);
                wv.CoreWebView2.WebMessageReceived += AwayWeb_WebMessageReceived;
                wv.NavigateToString(awayHtml);
            }
        }

        private void AwayWeb_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                Dictionary<string, object> msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
                if (msg == null || !msg.ContainsKey("type")) return;
                string type = Convert.ToString(msg["type"]);

                if (type == "AWAY_READY")
                {
                    BroadcastAwayState();
                }
                else if (type == "EXIT_AWAY")
                {
                    ExitAwayMode();
                }
                else if (type == "OPEN_SETTINGS")
                {
                    ExitAwayMode();
                    ShowSettingsWindow(null);
                }
                else if (type == "UPDATE_AWAY")
                {
                    Dictionary<string, object> p = msg["payload"] as Dictionary<string, object>;
                    if (p != null)
                    {
                        if (p.ContainsKey("showTimer"))
                        {
                            settings.showTimer = Convert.ToBoolean(p["showTimer"]);
                            SaveSettings(settings);
                        }
                        p["mediaBaseUrl"] = "https://awaymedia.local/";
                        activeAwayState = p;
                        activeAwayState["statuses"] = settings.statuses;
                        BroadcastAwayState();
                    }
                }
            }
            catch { }
        }

        private void BroadcastAwayState()
        {
            if (activeAwayState == null) return;
            object payload = new { type = "SYNC_STATE", payload = activeAwayState };
            for (int i = 0; i < awayWebs.Count; i++)
            {
                PostMessageToWeb(awayWebs[i], payload);
            }
        }

        private void LaunchNativeFallbackScreens(Screen[] screens, StatusItem item)
        {
            DateTime start = DateTime.Now;
            for (int i = 0; i < screens.Length; i++)
            {
                Screen scr = screens[i];
                Form f = new Form();
                f.StartPosition = FormStartPosition.Manual;
                f.Bounds = scr.Bounds;
                f.FormBorderStyle = FormBorderStyle.None;
                f.BackColor = Color.FromArgb(15, 17, 21);
                f.TopMost = true;
                f.KeyPreview = true;
                f.ShowInTaskbar = false;

                TableLayoutPanel panel = new TableLayoutPanel();
                panel.Dock = DockStyle.Fill;
                panel.ColumnCount = 1;
                panel.RowCount = 5;
                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 24));
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 24));

                Label lblBadge = new Label();
                lblBadge.Text = "  ● " + item.badge + "  ";
                lblBadge.Font = new Font("Microsoft JhengHei", 24, FontStyle.Bold);
                lblBadge.ForeColor = Color.FromArgb(17, 19, 24);
                lblBadge.BackColor = Color.FromArgb(255, 212, 0);
                lblBadge.AutoSize = true;
                lblBadge.Anchor = AnchorStyles.None;
                lblBadge.Padding = new Padding(14, 6, 14, 6);

                Label lblMain = new Label();
                lblMain.Text = item.main;
                lblMain.Font = new Font("Microsoft JhengHei", 120, FontStyle.Bold);
                lblMain.ForeColor = Color.FromArgb(255, 212, 0);
                lblMain.AutoSize = true;
                lblMain.Anchor = AnchorStyles.None;

                Label lblSub = new Label();
                lblSub.Text = item.sub + "  (離開時間：" + start.ToString("HH:mm") + ")";
                lblSub.Font = new Font("Microsoft JhengHei", 24, FontStyle.Bold);
                lblSub.ForeColor = Color.FromArgb(255, 243, 176);
                lblSub.AutoSize = true;
                lblSub.Anchor = AnchorStyles.None;

                panel.Controls.Add(new Label(), 0, 0);
                panel.Controls.Add(lblBadge, 0, 1);
                panel.Controls.Add(lblMain, 0, 2);
                panel.Controls.Add(lblSub, 0, 3);
                panel.Controls.Add(new Label(), 0, 4);
                f.Controls.Add(panel);

                EventHandler clickExit = delegate { if (settings.exitOnClick) ExitAwayMode(); };
                f.Click += clickExit;
                panel.Click += clickExit;
                lblMain.Click += clickExit;
                lblSub.Click += clickExit;
                f.KeyDown += delegate(object s, KeyEventArgs ke)
                {
                    if (ke.KeyCode == Keys.Escape || ke.KeyCode == Keys.Space || ke.KeyCode == Keys.Return) ExitAwayMode();
                };

                awayForms.Add(f);
                f.Show();
            }
        }

        private void ExitAwayMode()
        {
            try { NativeMethods.SetThreadExecutionState(NativeMethods.ES_CONTINUOUS); } catch { }

            for (int i = 0; i < awayWebs.Count; i++)
            {
                try { awayWebs[i].Dispose(); } catch { }
            }
            awayWebs.Clear();

            for (int i = 0; i < awayForms.Count; i++)
            {
                try
                {
                    if (!awayForms[i].IsDisposed) awayForms[i].Close();
                }
                catch { }
            }
            awayForms.Clear();
            activeAwayState = null;
        }

        private void PostMessageToWeb(WebView2 wv, object obj)
        {
            try
            {
                if (wv != null && !wv.IsDisposed && wv.CoreWebView2 != null)
                {
                    wv.CoreWebView2.PostWebMessageAsJson(json.Serialize(obj));
                }
            }
            catch { }
        }

        private void QuitApplication()
        {
            exiting = true;
            ExitAwayMode();
            hotkeyWindow.Dispose();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            ExitThread();
        }
    }
}
