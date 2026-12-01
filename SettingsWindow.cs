using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Switchboard
{
    /// <summary>macOS System Settings-style window: sidebar on the left, grouped rows on the right.</summary>
    internal sealed class SettingsWindow : Window
    {
        readonly App app;
        readonly Dictionary<string, Func<FrameworkElement>> builders = new Dictionary<string, Func<FrameworkElement>>();
        readonly Dictionary<string, RadioButton> nav = new Dictionary<string, RadioButton>();
        readonly ScrollViewer content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        readonly Border sidebar = new Border { Padding = new Thickness(10, 12, 10, 12) };
        readonly Border contentHost = new Border();
        string currentPage = "General";
        StackPanel shortcutList;
        StackPanel monitorInputs;

        AppSettings S => app.Settings;

        public SettingsWindow(App app)
        {
            this.app = app;
            Title = "Switchboard Settings";
            Width = 800;
            Height = 580;
            MinWidth = 700;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = (FontFamily)FindResource("UiFont");
            FontSize = 13;
            SetResourceReference(ForegroundProperty, "Text.Primary");
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            if (App.AppIcon != null) Icon = App.AppIcon;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            sidebar.Child = BuildSidebar();
            grid.Children.Add(sidebar);

            contentHost.Child = content;
            contentHost.SetResourceReference(Border.BackgroundProperty, "Content.Bg");
            contentHost.CornerRadius = new CornerRadius(10, 0, 0, 0);
            Grid.SetColumn(contentHost, 1);
            grid.Children.Add(contentHost);

            Content = grid;

            builders["General"] = GeneralPage;
            builders["Displays"] = DisplaysPage;
            builders["Keep Awake"] = KeepAwakePage;
            builders["Shortcuts"] = ShortcutsPage;
            builders["About"] = AboutPage;

            SourceInitialized += (s, e) => ApplyGlass();
            Theme.Changed += OnTheme;
            Closed += (s, e) => { Theme.Changed -= OnTheme; app.ShortcutsChanged -= RebuildShortcutList; };
            app.ShortcutsChanged += RebuildShortcutList;

            ShowPage("General");
        }

        void OnTheme()
        {
            ApplyGlass();
            ShowPage(currentPage); // rebuild so code-made tiles pick up colours
        }

        internal void ApplyGlass()
        {
            if (new WindowInteropHelper(this).Handle == IntPtr.Zero) return;
            bool on = Glass.Apply(this, Glass.Mica, S.UseGlass);
            if (on) sidebar.Background = Brushes.Transparent;
            else sidebar.SetResourceReference(Border.BackgroundProperty, "Sidebar.Solid");
        }

        // ---------- sidebar ----------

        FrameworkElement BuildSidebar()
        {
            var stack = new StackPanel();

            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 4, 0, 16) };
            if (App.AppIcon != null)
                header.Children.Add(new Image { Source = App.AppIcon, Width = 30, Height = 30, Margin = new Thickness(0, 0, 10, 0) });
            var title = Ui.Text("Switchboard", 15, weight: FontWeights.SemiBold);
            header.Children.Add(title);
            stack.Children.Add(header);

            AddNav(stack, "General", "I.Gear", Color.FromRgb(0x8E, 0x8E, 0x93), Color.FromRgb(0x63, 0x63, 0x66));
            AddNav(stack, "Displays", "I.Display", Color.FromRgb(0x40, 0x9C, 0xFF), Color.FromRgb(0x00, 0x6E, 0xE6));
            AddNav(stack, "Keep Awake", "I.Cup", Color.FromRgb(0xFF, 0xA9, 0x3A), Color.FromRgb(0xF0, 0x7A, 0x00));
            AddNav(stack, "Shortcuts", "I.Grid", Color.FromRgb(0xBF, 0x5A, 0xF2), Color.FromRgb(0x8E, 0x44, 0xD6));
            AddNav(stack, "About", "I.Info", Color.FromRgb(0x8E, 0x8E, 0x93), Color.FromRgb(0x63, 0x63, 0x66));
            return stack;
        }

        void AddNav(Panel parent, string name, string icon, Color top, Color bottom)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.ColorTile(icon, top, bottom, 22, 13));
            var t = new TextBlock { Text = name, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(t);
            var rb = new RadioButton { Style = Ui.Style("SidebarItem"), Content = row, GroupName = "nav" };
            rb.Checked += (s, e) => { if (currentPage != name) ShowPage(name); };
            nav[name] = rb;
            parent.Children.Add(rb);
        }

        internal void ShowPage(string name)
        {
            if (!builders.ContainsKey(name)) name = "General";
            currentPage = name;
            if (nav.TryGetValue(name, out var rb) && rb.IsChecked != true) rb.IsChecked = true;
            shortcutList = null;
            monitorInputs = null;
            content.Content = builders[name]();
            content.ScrollToTop();
        }

        // ---------- layout helpers ----------

        static StackPanel Page(string title, params UIElement[] children)
        {
            var p = new StackPanel { Margin = new Thickness(28, 22, 28, 28), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Stretch };
            var t = Ui.Text(title, 22, weight: FontWeights.Bold);
            t.FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont");
            t.Margin = new Thickness(2, 0, 0, 4);
            p.Children.Add(t);
            foreach (var c in children) if (c != null) p.Children.Add(c);
            return p;
        }

        static FrameworkElement Group(string header, params FrameworkElement[] rows)
        {
            var outer = new StackPanel();
            if (!string.IsNullOrEmpty(header))
            {
                var h = Ui.Text(header, 12, "Text.Secondary", FontWeights.SemiBold);
                h.Margin = new Thickness(4, 20, 0, 7);
                outer.Children.Add(h);
            }
            var inner = new StackPanel();
            bool first = true;
            foreach (var r in rows)
            {
                if (r == null) continue;
                if (!first) inner.Children.Add(Ui.Separator(14));
                inner.Children.Add(r);
                first = false;
            }
            outer.Children.Add(new Border { Style = Ui.Style("Group"), Child = inner });
            return outer;
        }

        static FrameworkElement Row(string label, string sub, FrameworkElement control)
        {
            var g = new Grid { Margin = new Thickness(14, 10, 12, 10), MinHeight = 26 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            text.Children.Add(Ui.Text(label, 13));
            if (!string.IsNullOrEmpty(sub))
            {
                var s = Ui.Text(sub, 11.5, "Text.Secondary");
                s.Margin = new Thickness(0, 2, 0, 0);
                text.Children.Add(s);
            }
            g.Children.Add(text);

            if (control != null)
            {
                control.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(control, 1);
                g.Children.Add(control);
            }
            return g;
        }

        static FrameworkElement Note(string text)
        {
            var t = Ui.Text(text, 11.5, "Text.Secondary");
            t.Margin = new Thickness(4, 8, 4, 0);
            return t;
        }

        void Save() => app.SaveSettings();

        // ---------- General ----------

        FrameworkElement GeneralPage()
        {
            return Page("General",
                Group("Startup",
                    Row("Open at login", "Starts quietly in the tray when you sign in.",
                        Ui.Switch(S.LaunchAtLogin, v => { S.LaunchAtLogin = v; Save(); app.ApplyLaunchAtLogin(); }))),

                Group("Appearance",
                    Row("Appearance", null,
                        Ui.Popup(new[] { ("Match Windows", "System"), ("Light", "Light"), ("Dark", "Dark") }, S.Theme,
                            v => { S.Theme = v; Save(); Theme.Apply(v); })),
                    Row("Frosted glass",
                        Glass.Supported ? "Blurs what's behind the panel, like Control Center." : "Needs Windows 11 version 22H2 or newer.",
                        Ui.Switch(S.UseGlass, v => { S.UseGlass = v; Save(); app.ReapplyGlass(); }))),

                Group("Keyboard Shortcuts",
                    Row("Turn off displays", null, HotkeyBox(() => S.HotkeyDisplaysOff, v => S.HotkeyDisplaysOff = v)),
                    Row("Open Switchboard", null, HotkeyBox(() => S.HotkeyPanel, v => S.HotkeyPanel = v)),
                    Row("Turn Keep Awake on or off", null, HotkeyBox(() => S.HotkeyKeepAwake, v => S.HotkeyKeepAwake = v))),
                Note("Click a box, then press the keys. Backspace clears it. These work in every app, including Houdini and Resolve."),

                Group("From Other Apps",
                    Row("Turn off displays from a Stream Deck or script",
                        "Run Switchboard.exe --displays-off. It uses the running copy, so the delay and settings above apply.",
                        Ui.Pill("Copy Command", () =>
                        {
                            try { Clipboard.SetText("\"" + Environment.ProcessPath + "\" --displays-off"); } catch { }
                        }, primary: false))));
        }

        TextBox HotkeyBox(Func<string> get, Action<string> set)
        {
            string Display(string v) => string.IsNullOrWhiteSpace(v) ? "None" : App.PrettyHotkey(v);
            var tb = new TextBox
            {
                Text = Display(get()),
                Width = 180,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = false,
                TextAlignment = TextAlignment.Center,
                Cursor = Cursors.Arrow,
                IsUndoEnabled = false,
            };
            tb.GotKeyboardFocus += (s, e) => { app.SuspendHotkeys(true); tb.Text = "Type shortcut…"; };
            tb.LostKeyboardFocus += (s, e) => { tb.Text = Display(get()); app.SuspendHotkeys(false); };
            tb.PreviewKeyDown += (s, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                var mods = Keyboard.Modifiers;
                if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                    key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return;

                if (mods == ModifierKeys.None && (key == Key.Back || key == Key.Delete))
                {
                    set("");
                    Save();
                    Keyboard.ClearFocus();
                    return;
                }
                if (mods == ModifierKeys.None && key == Key.Escape) { Keyboard.ClearFocus(); return; }

                bool fKey = key >= Key.F1 && key <= Key.F24;
                if (mods == ModifierKeys.None && !fKey) return; // needs Ctrl, Alt, Shift or Win

                set(Hotkeys.Format(mods, key));
                Save();
                Keyboard.ClearFocus();
            };
            return tb;
        }

        // ---------- Displays ----------

        FrameworkElement DisplaysPage()
        {
            var delays = new[] { ("Immediately", 0), ("¼ second", 250), ("½ second", 500), ("1 second", 1000), ("2 seconds", 2000) };

            var nameBox = new TextBox { Text = S.OtherPcName, Width = 180 };
            nameBox.LostKeyboardFocus += (s, e) =>
            {
                var v = nameBox.Text.Trim();
                S.OtherPcName = v.Length == 0 ? "Second PC" : v;
                Save();
            };

            monitorInputs = new StackPanel();
            monitorInputs.Children.Add(Row("Reading your displays…", "This takes a few seconds while each monitor answers.", null));

            var greetName = new TextBox { Text = S.GoodnightName, Width = 180 };
            var greetPreview = Ui.Text(GoodnightOverlay.Message(S.GoodnightName), 11.5, "Text.Secondary");
            greetName.TextChanged += (s, e) => greetPreview.Text = "Shows \u201C" + GoodnightOverlay.Message(greetName.Text) + "\u201D";
            greetName.LostKeyboardFocus += (s, e) => { S.GoodnightName = greetName.Text.Trim(); Save(); };
            greetName.KeyDown += (s, e) => { if (e.Key == Key.Enter) Keyboard.ClearFocus(); };
            greetPreview.Text = "Shows \u201C" + GoodnightOverlay.Message(S.GoodnightName) + "\u201D";
            greetName.IsEnabled = S.GoodnightEnabled;

            var nameRow = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            nameRow.Children.Add(greetName);
            greetPreview.Margin = new Thickness(2, 4, 0, 0);
            greetPreview.HorizontalAlignment = HorizontalAlignment.Right;
            nameRow.Children.Add(greetPreview);

            var previewButton = Ui.Pill("Preview", async () =>
            {
                S.GoodnightName = greetName.Text.Trim();
                Save();
                await GoodnightOverlay.Play(S.GoodnightName, preview: true);
            }, primary: false);
            previewButton.IsEnabled = S.GoodnightEnabled;

            var page = Page("Displays",
                Group("Turn Off Displays",
                    Row("Goodnight screen",
                        "Dims every display and says goodnight for a moment before they turn off. Press any key or click to cancel.",
                        Ui.Switch(S.GoodnightEnabled, v =>
                        {
                            S.GoodnightEnabled = v;
                            if (v) GoodnightOverlay.Warmup();
                            greetName.IsEnabled = v;
                            previewButton.IsEnabled = v;
                            Save();
                        })),
                    Row("Name", null, nameRow),
                    Row("See how it looks", "Plays the goodnight screen without turning anything off.", previewButton),
                    Row("Delay", "Used when the goodnight screen is off. Gives your hand time to leave the mouse.",
                        Ui.Popup(delays, S.DisplayOffDelayMs, v => { S.DisplayOffDelayMs = v; Save(); })),
                    Row("Ignore small mouse bumps",
                        "If the mouse only moves in the first two seconds, the displays go back off. A click or key press still wakes them.",
                        Ui.Switch(S.WiggleGuard, v => { S.WiggleGuard = v; Save(); })),
                    Row("Lock the PC too", "Locks Windows as the displays turn off.",
                        Ui.Switch(S.LockOnDisplayOff, v => { S.LockOnDisplayOff = v; Save(); }))),
                Note("This is the same \"turn off the display\" Windows does after your screen timeout: the monitors go into standby, any input wakes them, and sleep, renders and downloads carry on as normal."),

                Group("Brightness",
                    Row("Show brightness sliders", "Uses DDC/CI. If a display is missing, turn DDC/CI on in its on-screen menu.",
                        Ui.Switch(S.ShowBrightness, v => { S.ShowBrightness = v; Save(); }))),

                Group("Switching to Your Other PC",
                    Row("Other PC's name", "Shown on the switch button.", nameBox),
                    monitorInputs),
                Note("For each monitor, choose the input your other PC is plugged into, then press Test to check it switches (it comes back after 8 seconds). The panel then gets a button that switches them all at once. Install Switchboard on the other PC too, set up the other way round, and its button switches them back. Your KVM still handles the keyboard and mouse."));

            LoadMonitorInputs();
            return page;
        }

        async void LoadMonitorInputs()
        {
            var host = monitorInputs;
            var rows = await Task.Run(() =>
            {
                var result = new List<(MonitorInfo Mon, int Current, List<int> Supported)>();
                foreach (var m in Monitors.Refresh().Where(x => x.Ddc))
                    result.Add((m, Monitors.GetInput(m), Monitors.GetSupportedInputs(m)));
                return result;
            });
            if (host == null || host != monitorInputs) return; // page changed

            host.Children.Clear();
            if (rows.Count == 0)
            {
                host.Children.Add(Row("No displays answered", "Input switching needs DDC/CI turned on in each monitor's menu.", null));
                return;
            }

            bool first = true;
            foreach (var r in rows)
            {
                if (!first) host.Children.Add(Ui.Separator(14));
                first = false;

                var cfg = S.MonitorFor(r.Mon.Key, r.Mon.Name);
                int thisPc = Monitors.ThisPcInput(r.Mon, r.Current, r.Supported);
                var codes = new List<int>(r.Supported);
                if (codes.Count == 0) codes.AddRange(Monitors.CommonInputs.Select(c => c.Code));
                if (cfg.OtherInput > 0 && !codes.Contains(cfg.OtherInput)) codes.Add(cfg.OtherInput);

                var options = new List<(string Label, int Value)> { ("Not set", 0) };
                foreach (var code in codes)
                {
                    string label = Monitors.InputName(code) + (code == thisPc ? "  (this PC)" : "");
                    options.Add((label, code));
                }

                string sub = thisPc == 0 ? "Couldn't tell which input this PC is on"
                    : thisPc == r.Current ? "This PC is on " + Monitors.InputName(thisPc)
                    : "This PC is on " + Monitors.InputName(thisPc) + " (from the cable; the monitor doesn't say)";
                if (r.Mon.IsLg && NvDdc.Available) sub += ". Uses LG's input command too.";
                if (cfg.OneWay) sub = sub.TrimEnd('.') + ". Once switched, this monitor stops listening to this PC. Switch it back with its input button, or from the other PC.";

                var mon = r.Mon;
                Button test = null;
                test = Ui.Pill("Test", async () =>
                {
                    if (cfg.OtherInput <= 0 || thisPc <= 0) return;
                    test.IsEnabled = false;
                    test.Content = "Switching…";
                    await Task.Run(() => Monitors.SetInput(mon, cfg.OtherInput));
                    for (int left = 8; left > 0; left--)
                    {
                        test.Content = "Back in " + left + "…";
                        await Task.Delay(1000);
                    }
                    await Task.Run(() => Monitors.SetInput(mon, thisPc));

                    // Some monitors drop their connection to this PC once they switch away, so
                    // nothing sent from here can reach them. Check, and say so instead of failing silently.
                    await Task.Delay(3000);
                    bool back = Monitors.IsConnected(mon.Device);
                    if (!back)
                        app.Notify(mon.Name + " didn't come back",
                            "It stops listening to this PC once it switches. Use its input button to come back, or switch it back from " + S.OtherPcName + ".");
                    if (cfg.OneWay != !back) { cfg.OneWay = !back; Save(); }
                    test.Content = "Test";
                    test.IsEnabled = cfg.OtherInput > 0;
                    if (host == monitorInputs) LoadMonitorInputs(); // refresh the row's note
                }, primary: false);
                test.IsEnabled = cfg.OtherInput > 0 && thisPc > 0;
                test.ToolTip = "Switches this monitor to the other PC's input, then back after 8 seconds.";
                test.Margin = new Thickness(8, 0, 0, 0);

                var controls = new StackPanel { Orientation = Orientation.Horizontal };
                controls.Children.Add(Ui.Popup(options, cfg.OtherInput, v =>
                {
                    cfg.OtherInput = v;
                    test.IsEnabled = v > 0 && thisPc > 0;
                    Save();
                }));
                controls.Children.Add(test);
                host.Children.Add(Row(r.Mon.Name, sub, controls));
            }
            Save(); // records monitor names
        }

        // ---------- Keep Awake ----------

        FrameworkElement KeepAwakePage()
        {
            var durations = KeepAwake.Durations.Select(d => (d.Label, d.Minutes)).ToList();

            var procBox = new TextBox { Text = string.Join(", ", S.RenderProcesses), Width = 240 };
            procBox.LostKeyboardFocus += (s, e) =>
            {
                S.RenderProcesses = procBox.Text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                procBox.Text = string.Join(", ", S.RenderProcesses);
                Save();
            };

            var finish = new[] { ("Do nothing", "Nothing"), ("Turn off displays", "DisplaysOff"), ("Sleep", "Sleep") };

            return Page("Keep Awake",
                Group("Keep Awake",
                    Row("Clicking the cup keeps the PC awake", "The arrow next to it has the other choices.",
                        Ui.Popup(durations, S.KeepAwakeDefaultMinutes, v => { S.KeepAwakeDefaultMinutes = v; Save(); })),
                    Row("Keep displays on too",
                        "When off, only sleep is blocked and the displays still turn off on their usual timer.",
                        Ui.Switch(S.KeepDisplaysOn, v => { S.KeepDisplaysOn = v; Save(); app.Awake.Reapply(); }))),

                Group("Until Renders Finish",
                    Row("Programs to watch", "Program names, separated by commas.", procBox),
                    Row("When the last one closes", "Keep Awake ends a minute after the last watched program exits.",
                        Ui.Popup(finish, S.RenderFinishedAction, v => { S.RenderFinishedAction = v; Save(); }))),
                Note("husk is Karma's renderer (and runs Husk/USD Render ROPs), hython and hbatch run Houdini from the command line, mantra is Mantra. Add others, like a Deadline worker, if you use them. Turning off the displays during a render is fine: Keep Awake still stops the PC sleeping."));
        }

        // ---------- Shortcuts ----------

        FrameworkElement ShortcutsPage()
        {
            shortcutList = new StackPanel();
            RebuildShortcutList();

            var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var addApp = Ui.Pill("Add App or File…", () => ShortcutDialogs.AddFiles(this, app));
            var addFolder = Ui.Pill("Add Folder…", () => ShortcutDialogs.AddFolder(this, app), primary: false);
            var addWeb = Ui.Pill("Add Website…", () => ShortcutDialogs.AddWebsite(this, app), primary: false);
            addFolder.Margin = addWeb.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(addApp);
            buttons.Children.Add(addFolder);
            buttons.Children.Add(addWeb);

            var page = Page("Shortcuts",
                Group(null, shortcutList),
                buttons,
                Note("You can also drag apps, folders, files and links from Explorer or your browser onto this window. Right-click a tile in the panel to rename or remove it."));

            page.AllowDrop = true;
            page.Background = Brushes.Transparent;
            page.DragOver += (s, e) => { e.Effects = ShortcutDialogs.CanAccept(e.Data) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
            page.Drop += (s, e) => { ShortcutDialogs.AcceptDrop(e.Data, app); e.Handled = true; };
            return page;
        }

        void RebuildShortcutList()
        {
            var host = shortcutList;
            if (host == null) return;
            host.Children.Clear();

            var list = S.Shortcuts;
            if (list.Count == 0)
            {
                host.Children.Add(Row("No shortcuts yet", "Add some below, or drag them here.", null));
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                var sc = list[i];
                if (i > 0) host.Children.Add(Ui.Separator(56));

                var g = new Grid { Margin = new Thickness(12, 8, 8, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                FrameworkElement icon;
                var img = ShellIcons.Get(sc.Target);
                if (img != null)
                {
                    var im = new Image { Source = img, Width = 32, Height = 32 };
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                    icon = im;
                }
                else
                {
                    icon = ShellIcons.IsUrl(sc.Target)
                        ? Ui.ColorTile("I.Globe", Color.FromRgb(0x5A, 0xC8, 0xFA), Color.FromRgb(0x00, 0x7A, 0xFF), 32, 18)
                        : Ui.ColorTile("I.Grid", Color.FromRgb(0x8E, 0x8E, 0x93), Color.FromRgb(0x63, 0x63, 0x66), 32, 16);
                }
                icon.Margin = new Thickness(0, 0, 12, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(icon);

                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBox { Text = sc.Name, BorderThickness = new Thickness(0), Padding = new Thickness(2, 1, 2, 1), Background = Brushes.Transparent, ToolTip = "Click to rename" };
                name.LostKeyboardFocus += (s, e) =>
                {
                    var v = name.Text.Trim();
                    if (v.Length > 0 && v != sc.Name) { sc.Name = v; app.ShortcutsEdited(); }
                    else name.Text = sc.Name;
                };
                name.KeyDown += (s, e) => { if (e.Key == Key.Enter) Keyboard.ClearFocus(); };
                text.Children.Add(name);
                var path = Ui.Text(sc.Target, 11, "Text.Secondary");
                path.TextWrapping = TextWrapping.NoWrap;
                path.TextTrimming = TextTrimming.CharacterEllipsis;
                path.Margin = new Thickness(3, 1, 0, 0);
                path.ToolTip = sc.Target;
                text.Children.Add(path);
                Grid.SetColumn(text, 1);
                g.Children.Add(text);

                var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                var up = Ui.IconButton("I.ChevronUp", 13, "Move up", () => app.MoveShortcut(sc, -1));
                var down = Ui.IconButton("I.ChevronDown", 13, "Move down", () => app.MoveShortcut(sc, +1));
                up.IsEnabled = i > 0;
                down.IsEnabled = i < list.Count - 1;
                tools.Children.Add(up);
                tools.Children.Add(down);
                tools.Children.Add(Ui.IconButton("I.Trash", 13, "Remove", () => app.RemoveShortcut(sc)));
                Grid.SetColumn(tools, 2);
                g.Children.Add(tools);

                host.Children.Add(g);
            }
        }

        // ---------- About ----------

        FrameworkElement UpdatesRow()
        {
            var u = app.Updates;
            if (u == null || !u.Enabled)
                return Row("Updates", "Off for this copy. Install Switchboard with Setup to get updates automatically.", null);
            if (u.Ready != null)
                return Row("Updates", "Version " + u.Ready.Version + " is downloaded.",
                    Ui.Pill("Restart to Update", () => u.InstallNow()));
            Button check = null;
            check = Ui.Pill("Check Now", async () =>
            {
                check.IsEnabled = false;
                string result = await u.CheckAsync();
                ShowPage("About");
                app.Notify("Switchboard", result);
            }, primary: false);
            return Row("Updates", "Checked every 4 hours. Updates install when Switchboard is idle.", check);
        }

        FrameworkElement AboutPage()
        {
            var hero = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 28, 0, 8) };
            if (App.AppIcon != null)
                hero.Children.Add(new Image { Source = App.AppIcon, Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Center });
            var name = Ui.Text("Switchboard", 22, weight: FontWeights.Bold);
            name.FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont");
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 12, 0, 2);
            hero.Children.Add(name);
            var ver = Ui.Text("Version " + typeof(App).Assembly.GetName().Version.ToString(3), 12, "Text.Secondary");
            ver.HorizontalAlignment = HorizontalAlignment.Center;
            hero.Children.Add(ver);
            var blurb = Ui.Text("Turn off your displays, keep the PC awake through renders, set brightness and jump to your apps, all from the tray.", 12.5, "Text.Secondary");
            blurb.TextAlignment = TextAlignment.Center;
            blurb.MaxWidth = 380;
            blurb.HorizontalAlignment = HorizontalAlignment.Center;
            blurb.Margin = new Thickness(0, 12, 0, 0);
            hero.Children.Add(blurb);

            return Page("About",
                hero,
                Group(null,
                    UpdatesRow(),
                    Row("Settings and log", SettingsStore.Folder,
                        Ui.Pill("Open Folder", () => { try { Process.Start("explorer.exe", "\"" + SettingsStore.Folder + "\""); } catch { } }, primary: false)),
                    Row("Quit Switchboard", "Keep Awake turns off when Switchboard quits.",
                        Ui.Pill("Quit", () => app.Quit(), primary: false))));
        }
    }
}
