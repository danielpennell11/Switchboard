using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace Switchboard
{
    public partial class App : Application
    {
        const string InstanceName = @"Local\Switchboard.Instance";
        const string ShowEventName = @"Local\Switchboard.Show";
        const string OffEventName = @"Local\Switchboard.DisplaysOff";

        public const int HotkeyDisplaysOff = 1, HotkeyPanel = 2, HotkeyKeepAwake = 3;

        internal AppSettings Settings { get; private set; }
        internal MessageWindow Msg { get; private set; }
        internal DisplayPower Power { get; private set; }
        internal KeepAwake Awake { get; private set; }
        internal Updater Updates { get; private set; }
        internal Wellbeing Wellbeing { get; private set; }

        internal event Action ShortcutsChanged;
        internal event Action SettingsChanged;

        PanelWindow panel;
        SettingsWindow settingsWindow;
        WF.NotifyIcon tray;
        WF.ToolStripMenuItem trayAwake, trayUpdate;
        readonly List<WF.ToolStripItem> traySwitchItems = new List<WF.ToolStripItem>();
        Mutex mutex;
        EventWaitHandle showEvent, offEvent;
        bool hotkeysSuspended;
        bool quitting;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool wantOff = e.Args.Any(a => a.Equals("--displays-off", StringComparison.OrdinalIgnoreCase) || a.Equals("/off", StringComparison.OrdinalIgnoreCase));
            bool background = e.Args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));

            // After Restart, the old copy may still be closing: wait for it rather than handing off to it.
            bool restarting = e.Args.Any(a => a.Equals("--restart", StringComparison.OrdinalIgnoreCase));
            mutex = new Mutex(false, InstanceName);
            bool first;
            try { first = mutex.WaitOne(restarting ? TimeSpan.FromSeconds(15) : TimeSpan.Zero); }
            catch (AbandonedMutexException) { first = true; }   // the old copy ended without letting go
            if (!first)
            {
                // Already running: hand the request to it.
                try
                {
                    using var ev = EventWaitHandle.OpenExisting(wantOff ? OffEventName : ShowEventName);
                    ev.Set();
                }
                catch { }
                mutex.Dispose();
                mutex = null;
                Shutdown();
                return;
            }

            DispatcherUnhandledException += (s, a) =>
            {
                a.Handled = true;
                if (IsRenderFailure(a.Exception))
                {
                    // Logged once: a dead render thread throws on every window message after this.
                    if (!recovering) Log("Unhandled: " + a.Exception);
                    RecoverFromRenderFailure();
                    return;
                }
                Log("Unhandled: " + a.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Log("Fatal: " + a.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (s, a) => { Log("Task: " + a.Exception); a.SetObserved(); };

            WF.Application.EnableVisualStyles();

            // Developer builds only: SWITCHBOARD_SIMULATE_RENDER_FAILURE=1 fakes a dead render thread after a few seconds.
            if (!Updater.IsInstalledCopy && Environment.GetEnvironmentVariable("SWITCHBOARD_SIMULATE_RENDER_FAILURE") == "1")
            {
                var fail = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                fail.Tick += (s, a) => throw new System.Runtime.InteropServices.COMException("UCEERR_RENDERTHREADFAILURE (simulated)", unchecked((int)0x88980406));
                fail.Start();   // keeps failing, like a real dead render thread
            }

            Settings = SettingsStore.Load();
            Theme.Apply(Settings.Theme);

            Msg = new MessageWindow();
            Awake = new KeepAwake(() => Settings);
            Power = new DisplayPower(Msg, () => Settings, Awake);

            // Carried over a restart (Settings › Advanced, or recovering from a graphics driver reset).
            if (e.Args.FirstOrDefault(a => a.StartsWith("--keep-awake=", StringComparison.OrdinalIgnoreCase)) is string awakeArg
                && int.TryParse(awakeArg.Substring("--keep-awake=".Length), out int awakeMinutes))
                Awake.Start(awakeMinutes);

            Msg.Hotkey += OnHotkey;
            Msg.ThemeChanged += () => Theme.Refresh();
            Theme.Changed += UpdateTrayIcon;
            Awake.Changed += UpdateTrayIcon;

            CreateTray();
            RegisterHotkeys(notifyOnFailure: true);
            ApplyLaunchAtLogin();

            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            offEvent = new EventWaitHandle(false, EventResetMode.AutoReset, OffEventName);
            ThreadPool.RegisterWaitForSingleObject(showEvent, (s, t) => Dispatcher.BeginInvoke(new Action(ShowPanel)), null, -1, false);
            ThreadPool.RegisterWaitForSingleObject(offEvent, (s, t) => Dispatcher.BeginInvoke(new Action(() => Power.TurnOff())), null, -1, false);

            Wellbeing = new Wellbeing(this);
            panel = new PanelWindow(this);

            // Install downloaded updates only when nothing would be interrupted.
            Updates = new Updater
            {
                CanRestartNow = () => !Awake.IsOn && Power.DisplaysOn && !GoodnightOverlay.IsShowing
                    && !panel.IsVisible && settingsWindow == null,
                Automatic = () => Settings.AutoUpdate,
                ExitApp = Quit,
            };
            Updates.Downloaded += TrayMenuStale;
            Updates.FoundUpdate += v => TrayMenuStale();
            SettingsChanged += TrayMenuStale;
            Awake.Changed += TrayMenuStale;
            Theme.Changed += TrayMenuStale;
            Updates.FoundUpdate += v =>
            {
                if (Settings.NotifiedUpdate == v) return;   // say so once per version
                Settings.NotifiedUpdate = v;
                SaveSettings();
                Notify("Switchboard " + v + " is available", "Click to see the update in Settings.", () => ShowSettings("About"));
            };

            // Once after an update: what changed, and where to read more.
            if (WhatsNew.ShouldShow(Settings))
                Notify("Switchboard updated to " + WhatsNew.Version, WhatsNew.Current[0] + " Click to see what's new.", () => ShowSettings("About"), 10000);
            SettingsStore.Save(Settings);   // remembers this version

            // Build the goodnight screen in the background so its first use is smooth.
            Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(1500);
                if (Settings.GoodnightEnabled) GoodnightOverlay.Warmup();
            });
            Msg.DisplaysChanged += () => Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(1500);
                if (Settings.GoodnightEnabled) GoodnightOverlay.Warmup();
            });

            if (wantOff)
            {
                Power.TurnOff();
            }
            else if (Settings.FirstRun)
            {
                Settings.FirstRun = false;
                SaveSettings();
                Notify("Switchboard is in your tray", "Click its icon, or press " + PrettyHotkey(Settings.HotkeyPanel) + ", to open it.");
                ShowPanel();
            }
            else if (!background)
            {
                ShowPanel();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Cleanup();
            base.OnExit(e);
        }

        void Cleanup()
        {
            try { Wellbeing?.Stop(); } catch { }
            try
            {
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
                if (Msg != null)
                {
                    for (int id = 1; id <= 3; id++) Native.UnregisterHotKey(Msg.Handle, id);
                }
                Native.SetThreadExecutionState(0x80000000); // release any keep-awake request
                Monitors.ReleaseAll();
            }
            catch { }
            try
            {
                var m = mutex;
                mutex = null;
                m?.ReleaseMutex();
                m?.Dispose();
            }
            catch { }
        }

        /// <summary>Quits and starts again in the tray (Settings › Advanced). Keep Awake stays on if it was.</summary>
        internal void Restart()
        {
            try
            {
                StartNewCopy();
                Log("Restarting.");
                Quit();
            }
            catch (Exception ex) { Notify("Switchboard", "Couldn't restart: " + ex.Message); }
        }

        /// <summary>Starts another copy in the tray that waits for this one to finish closing.</summary>
        void StartNewCopy()
        {
            string args = "--background --restart";
            if (Awake != null && Awake.IsOn)
            {
                int minutes = Awake.Mode == AwakeMode.Timed ? Math.Max(1, (int)Math.Ceiling((Awake.EndsAt - DateTime.UtcNow).TotalMinutes)) : 0;
                args += " --keep-awake=" + minutes;
            }
            Process.Start(new ProcessStartInfo(Environment.ProcessPath, args) { UseShellExecute = false });
        }

        // ---------- recovering from graphics driver resets ----------

        bool recovering;
        static readonly TimeSpan RecoveryWindow = TimeSpan.FromMinutes(30);
        const int MaxRecoveries = 3;

        /// <summary>
        /// WPF's render thread died (UCEERR_* errors, 0x889804xx). It happens when the graphics driver resets or
        /// Windows' desktop compositor crashes. WPF can't draw again in this process, so windows would only show
        /// blank boxes: the only cure is a fresh process.
        /// </summary>
        internal static bool IsRenderFailure(Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
                if (e is System.Runtime.InteropServices.COMException && ((uint)e.HResult & 0xFFFFFF00) == 0x88980400) return true;
            return false;
        }

        /// <summary>The restarts already done inside <see cref="RecoveryWindow"/> (kept in a file, as each one is a new process).</summary>
        internal static List<DateTime> RecentRecoveries(IEnumerable<string> lines, DateTime now) =>
            lines.Select(l => long.TryParse(l, out long ticks) ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue)
                 .Where(t => t <= now && now - t < RecoveryWindow).ToList();

        void RecoverFromRenderFailure()
        {
            if (recovering) return;
            recovering = true;

            string file = Path.Combine(SettingsStore.Folder, "recoveries.txt");
            var now = DateTime.UtcNow;
            List<DateTime> recent;
            try { recent = RecentRecoveries(File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>(), now); }
            catch { recent = new List<DateTime>(); }
            if (recent.Count >= MaxRecoveries)
            {
                Log($"Graphics: drawing failed again; not restarting ({MaxRecoveries} restarts in {RecoveryWindow.TotalMinutes:0} minutes).");
                Notify("Switchboard can't draw its windows", "The graphics driver keeps resetting. Restart your PC, or update your graphics driver.");
                return;
            }
            try { File.WriteAllLines(file, recent.Append(now).Select(t => t.Ticks.ToString())); } catch { }

            Log("Graphics: the display driver reset and Switchboard can't draw anymore. Restarting Switchboard in a few seconds.");
            // Give the driver a moment to finish resetting, so the new copy starts on a working GPU.
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            wait.Tick += (s, e) =>
            {
                wait.Stop();
                try
                {
                    StartNewCopy();
                    Cleanup();   // frees the tray icon, hotkeys, Keep Awake and the single-instance lock
                }
                catch (Exception ex) { Log("Graphics: couldn't restart: " + ex.Message); return; }
                Environment.Exit(0);   // not Shutdown(): shutting WPF down with a dead render thread crashes
            };
            wait.Start();
        }

        internal void Quit()
        {
            if (quitting) return;
            quitting = true;
            Cleanup();
            Msg?.Dispose();
            Shutdown();
        }

        // ---------- settings ----------

        internal void SaveSettings()
        {
            SettingsStore.Save(Settings);
            SettingsChanged?.Invoke();
        }

        internal void ApplyLaunchAtLogin()
        {
            // Only the installed copy may start with Windows. A test build (dist\, bin\) run by hand
            // must never take over the login entry, or the next restart starts that old copy.
            if (!Updater.IsInstalledCopy)
            {
                Log("Launch at login: left alone (not the installed copy).");
                return;
            }
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (Settings.LaunchAtLogin && !string.IsNullOrEmpty(Environment.ProcessPath))
                    k.SetValue("Switchboard", "\"" + Environment.ProcessPath + "\" --background");
                else
                    k.DeleteValue("Switchboard", false);
            }
            catch (Exception ex) { Log("Launch at login: " + ex.Message); }
        }

        /// <summary>Called by the uninstaller so Windows doesn't try to start a removed copy.</summary>
        internal static void RemoveLaunchAtLogin()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
                k?.DeleteValue("Switchboard", false);
            }
            catch { }
        }

        internal async void CheckForUpdates()
        {
            if (Updates == null) return;
            if (Updates.Ready != null) { Updates.InstallNow(); return; }
            if (Updates.Available != null)
            {
                string failed = await Updates.UpdateNowAsync();
                if (failed.Length > 0) Notify("Switchboard", failed);
                return;
            }
            Notify("Switchboard", await Updates.CheckAsync());
        }

        internal void ReapplyGlass()
        {
            panel?.ApplyGlass();
            settingsWindow?.ApplyGlass();
        }

        // ---------- hotkeys ----------

        /// <summary>Returns the hotkeys that another app already owns.</summary>
        internal List<string> RegisterHotkeys(bool notifyOnFailure = false)
        {
            var failed = new List<string>();
            if (Msg == null) return failed;
            if (!Hotkeys.Register(Msg.Handle, HotkeyDisplaysOff, Settings.HotkeyDisplaysOff)) failed.Add(Settings.HotkeyDisplaysOff);
            if (!Hotkeys.Register(Msg.Handle, HotkeyPanel, Settings.HotkeyPanel)) failed.Add(Settings.HotkeyPanel);
            if (!Hotkeys.Register(Msg.Handle, HotkeyKeepAwake, Settings.HotkeyKeepAwake)) failed.Add(Settings.HotkeyKeepAwake);
            if (notifyOnFailure && failed.Count > 0)
                Notify("Shortcut already in use", string.Join(", ", failed) + " is taken by another app. Pick a different one in Settings › General.");
            return failed;
        }

        internal void SuspendHotkeys(bool suspend)
        {
            if (suspend == hotkeysSuspended) return;
            hotkeysSuspended = suspend;
            if (suspend)
            {
                for (int id = 1; id <= 3; id++) Native.UnregisterHotKey(Msg.Handle, id);
            }
            else
            {
                RegisterHotkeys(notifyOnFailure: true);
            }
        }

        internal static string PrettyHotkey(string hk) => string.IsNullOrWhiteSpace(hk) ? "" : hk.Replace("+", " + ");

        void OnHotkey(int id)
        {
            switch (id)
            {
                case HotkeyDisplaysOff: Power.TurnOff(); break;
                case HotkeyPanel: panel.Toggle(); break;
                case HotkeyKeepAwake: ToggleAwake(); break;
            }
        }

        // ---------- actions ----------

        internal void ShowPanel() => panel?.ShowPanel();

        internal void ToggleAwake()
        {
            if (Awake.IsOn) Awake.Stop();
            else Awake.Start(Settings.KeepAwakeDefaultMinutes);
        }

        /// <summary>Switches every switched-on monitor that has an input set for <paramref name="pc"/>.</summary>
        internal void SwitchInputs(OtherPc pc)
        {
            if (!Settings.InputSwitchEnabled || pc == null) return;
            var configs = Settings.Monitors.Where(m => m.Switch && m.InputFor(pc.Id) > 0)
                .Select(m => (m.Key, Input: m.InputFor(pc.Id), Config: m)).ToList();
            if (configs.Count == 0)
            {
                ShowSettings("Displays");
                return;
            }
            panel?.HidePanel();
            Task.Run(() =>
            {
                var mons = Monitors.Current;
                if (mons.Count == 0 || mons.Any(m => m.Disposed)) mons = Monitors.Refresh();
                int done = 0;
                foreach (var c in configs)
                {
                    var m = mons.FirstOrDefault(x => string.Equals(x.Key, c.Key, StringComparison.OrdinalIgnoreCase));
                    if (m == null) continue;
                    if (m.ReportedInput >= 0) Monitors.Learn(m, c.Config, m.ReportedInput);
                    if (Monitors.SetInput(m, c.Input, Monitors.NeedsLgCommand(m, c.Config))) done++;
                }
                Dispatcher.BeginInvoke(new Action(SaveSettings)); // keeps what was learned about LG monitors
                if (done == 0)
                    Dispatcher.BeginInvoke(new Action(() => Notify("Couldn't switch inputs", "The displays didn't respond. Check that DDC/CI is on in their menus.")));
            });
        }

        // ---------- shortcuts ----------

        internal void AddShortcut(string target, string name = null)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            target = target.Trim().Trim('"');
            if (Settings.Shortcuts.Any(s => string.Equals(s.Target, target, StringComparison.OrdinalIgnoreCase))) return;
            Settings.Shortcuts.Add(new ShortcutItem { Target = target, Name = string.IsNullOrWhiteSpace(name) ? ShellIcons.NameFor(target) : name.Trim() });
            SaveSettings();
            ShortcutsChanged?.Invoke();
        }

        internal void RemoveShortcut(ShortcutItem s)
        {
            Settings.Shortcuts.Remove(s);
            SaveSettings();
            ShortcutsChanged?.Invoke();
        }

        internal void MoveShortcut(ShortcutItem s, int delta)
        {
            var list = Settings.Shortcuts;
            int i = list.IndexOf(s), j = i + delta;
            if (i < 0 || j < 0 || j >= list.Count) return;
            list.RemoveAt(i);
            list.Insert(j, s);
            SaveSettings();
            ShortcutsChanged?.Invoke();
        }

        internal void ShortcutsEdited()
        {
            SaveSettings();
            ShortcutsChanged?.Invoke();
        }

        internal void Launch(ShortcutItem s)
        {
            try
            {
                string target = Environment.ExpandEnvironmentVariables(s.Target);
                var psi = new ProcessStartInfo(target) { UseShellExecute = true };
                if (!string.IsNullOrWhiteSpace(s.Arguments)) psi.Arguments = s.Arguments;
                if (File.Exists(target)) psi.WorkingDirectory = Path.GetDirectoryName(target);
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Notify("Couldn't open " + s.Name, ex.Message);
            }
        }

        internal static void Reveal(string target)
        {
            try
            {
                string path = Environment.ExpandEnvironmentVariables(target);
                if (File.Exists(path) || Directory.Exists(path))
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }


        // ---------- settings window ----------

        internal void ShowSettings(string page)
        {
            panel?.HidePanel();
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow(this);
                settingsWindow.Closed += (s, e) => settingsWindow = null;
                settingsWindow.Show();
            }
            if (settingsWindow.WindowState == WindowState.Minimized) settingsWindow.WindowState = WindowState.Normal;
            settingsWindow.Activate();
            if (page != null) settingsWindow.ShowPage(page);
        }

        // ---------- tray ----------

        void CreateTray()
        {
            tray = new WF.NotifyIcon { Text = "Switchboard", Visible = true };
            UpdateTrayIcon();

            var menu = new WF.ContextMenuStrip
            {
                Renderer = new TrayRenderer(),
                Font = new System.Drawing.Font("Segoe UI", 9.5f),
                Padding = new WF.Padding(4),
                ShowCheckMargin = true,
                ShowImageMargin = false,
            };
            menu.Items.Add(TrayItem("Turn Off Displays", () => Power.TurnOff()));
            trayAwake = TrayItem("Keep Awake", ToggleAwake);
            menu.Items.Add(trayAwake);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add(TrayItem("Settings…", () => ShowSettings(null)));
            trayUpdate = TrayItem("Check for Updates", CheckForUpdates);
            menu.Items.Add(trayUpdate);
            menu.Items.Add(TrayItem("Quit Switchboard", Quit));
            trayMenu = menu;
            menu.Opening += (s, e) => RefreshTrayMenu();
            RefreshTrayMenu();
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) panel?.Toggle(); };
            tray.BalloonTipClicked += (s, e) => { var click = balloonClick ?? ShowPanel; balloonClick = null; click(); };
            tray.BalloonTipClosed += (s, e) => balloonClick = null;
        }

        WF.ContextMenuStrip trayMenu;

        /// <summary>
        /// Fills the tray menu in with the current state. Kept up to date ahead of time as well as on opening:
        /// Windows places the menu using its size from before Opening, so a menu that grows then (a
        /// "Switch Displays to …" item) used to open away from the cursor the first time.
        /// </summary>
        void RefreshTrayMenu()
        {
            var menu = trayMenu;
            if (menu == null) return;
            trayAwake.Checked = Awake.IsOn;
            trayAwake.Text = Awake.IsOn ? "Keep Awake  ·  " + Awake.Status : "Keep Awake";
            // One "Switch Displays to …" item per other PC, right after Keep Awake.
            foreach (var item in traySwitchItems) { menu.Items.Remove(item); item.Dispose(); }
            traySwitchItems.Clear();
            int at = menu.Items.IndexOf(trayAwake) + 1;
            foreach (var pc in Settings.SwitchablePcs.ToList())
            {
                var item = TrayItem("Switch Displays to " + pc.Name, () => SwitchInputs(pc));
                menu.Items.Insert(at++, item);
                traySwitchItems.Add(item);
            }
            trayUpdate.Visible = Updates != null && Updates.Enabled;
            trayUpdate.Text = Updates?.Ready is { } ready ? "Restart to Update to " + ready.Version
                : Updates?.Available is string available ? "Update to " + available + " and Restart"
                : "Check for Updates";
            menu.BackColor = Theme.IsDark ? System.Drawing.Color.FromArgb(43, 43, 45) : System.Drawing.Color.FromArgb(249, 249, 250);
        }

        /// <summary>Refreshes the tray menu between uses, never while it's open.</summary>
        void TrayMenuStale()
        {
            if (trayMenu != null && !trayMenu.Visible) RefreshTrayMenu();
        }

        static WF.ToolStripMenuItem TrayItem(string text, Action click)
        {
            var item = new WF.ToolStripMenuItem(text) { Padding = new WF.Padding(4, 3, 4, 3) };
            item.Click += (s, e) => click();
            return item;
        }

        string trayIconName;

        void UpdateTrayIcon()
        {
            if (tray == null) return;
            string name = (Theme.TaskbarDark() ? "tray-dark" : "tray-light") + (Awake != null && Awake.IsOn ? "-on" : "") + ".ico";
            if (name != trayIconName) try
            {
                trayIconName = name;
                using var s = Resource(name);
                if (s != null)
                {
                    var old = tray.Icon;
                    tray.Icon = new System.Drawing.Icon(s, WF.SystemInformation.SmallIconSize);
                    old?.Dispose();
                }
            }
            catch (Exception ex) { Log("Tray icon: " + ex.Message); }
            tray.Text = Awake != null && Awake.IsOn ? "Switchboard · Keep Awake " + Awake.Status.ToLowerInvariant() : "Switchboard";
            if (tray.Text.Length > 63) tray.Text = tray.Text.Substring(0, 63);
        }

        Action balloonClick;

        /// <summary>A Windows notification. Clicking it runs <paramref name="onClick"/>, or opens the panel.</summary>
        internal void Notify(string title, string text, Action onClick = null, int ms = 5000)
        {
            balloonClick = onClick;
            try { tray?.ShowBalloonTip(ms, title, text, WF.ToolTipIcon.None); } catch { }
        }

        // ---------- resources / logging ----------

        internal static Stream Resource(string logicalName) =>
            Assembly.GetExecutingAssembly().GetManifestResourceStream(logicalName);

        static ImageSource appIcon;
        internal static ImageSource AppIcon
        {
            get
            {
                if (appIcon != null) return appIcon;
                try
                {
                    using var s = Resource("app.png");
                    if (s != null)
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = s;
                        bmp.EndInit();
                        bmp.Freeze();
                        appIcon = bmp;
                    }
                }
                catch { }
                return appIcon;
            }
        }

        static readonly object logLock = new object();
        internal static void Log(string text)
        {
            try
            {
                lock (logLock)
                {
                    string path = Path.Combine(SettingsStore.Folder, "log.txt");
                    if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
