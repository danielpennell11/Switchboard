using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WF = System.Windows.Forms;

namespace Switchboard
{
    /// <summary>The Control Center-style panel that opens from the tray.</summary>
    public partial class PanelWindow : Window
    {
        readonly App app;
        DateTime hiddenAt = DateTime.MinValue;
        bool suppressHide;
        bool fromTop;
        Native.POINT anchor; // a point on the screen the panel is docked to
        int loadToken;
        List<MonitorInfo> monitors = new List<MonitorInfo>();

        internal PanelWindow(App app)
        {
            this.app = app;
            InitializeComponent();

            SourceInitialized += (s, e) => ApplyGlass();
            Deactivated += (s, e) => { if (!suppressHide) HidePanel(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) HidePanel(); };

            Theme.Changed += () => { ApplyGlass(); if (IsVisible) BuildTiles(); };
            app.Awake.Changed += UpdateAwake;
            app.ShortcutsChanged += BuildTiles;
            app.Wellbeing.MoodChanged += () => { if (IsVisible) UpdateShiba(); };
            app.SettingsChanged += () => { if (IsVisible) RefreshStatic(); };
            app.Msg.DisplaysChanged += () => { if (IsVisible) LoadMonitors(); };
            // The brightness sliders arrive after the panel opens (and DPI can change as it moves
            // to another display), so keep it docked in the corner whenever its size changes.
            SizeChanged += (s, e) => { if (IsVisible) PositionNearTray(keepScreen: true); };

            // Create the window now so the first open is instant.
            new WindowInteropHelper(this).EnsureHandle();
            BuildTiles();
        }

        internal void ApplyGlass()
        {
            if (new WindowInteropHelper(this).Handle == IntPtr.Zero) return;
            bool on = Glass.Apply(this, Glass.Acrylic, app.Settings.UseGlass);
            Root.SetResourceReference(Border.BackgroundProperty, on ? "Panel.Tint" : "Panel.Solid");
        }

        // ---------- show / hide ----------

        public void Toggle()
        {
            if (IsVisible) HidePanel();
            else if ((DateTime.UtcNow - hiddenAt).TotalMilliseconds > 400) ShowPanel();
        }

        public void ShowPanel()
        {
            RefreshStatic();
            UpdateAwake();
            Root.Opacity = 0;
            if (!IsVisible) Show();
            UpdateLayout();
            PositionNearTray();

            Activate();
            Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(fromTop ? -10 : 10, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)));

            LoadMonitors();
        }

        public void HidePanel()
        {
            if (!IsVisible) return;
            hiddenAt = DateTime.UtcNow;
            Hide();
        }

        void PositionNearTray(bool keepScreen = false)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (!keepScreen && Native.GetCursorPos(out var cursor)) anchor = cursor;
            var pt = anchor;
            var screen = WF.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y));
            var wa = screen.WorkingArea;
            var b = screen.Bounds;
            double scale = Native.ScaleAt(pt);

            int w = (int)Math.Ceiling(ActualWidth * scale);
            int h = (int)Math.Ceiling(ActualHeight * scale);
            int m = (int)Math.Round(12 * scale);

            // Sit in the corner next to the taskbar, like Windows' own flyouts.
            int x = wa.Right - w - m;
            int y = wa.Bottom - h - m;
            fromTop = false;
            if (wa.Top > b.Top) { y = wa.Top + m; fromTop = true; }      // taskbar at the top
            if (wa.Left > b.Left) x = wa.Left + m;                         // taskbar on the left

            // Never hang off the screen or over the taskbar.
            x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));

            Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }

        // ---------- status ----------

        ShibaPose? shownPose;

        /// <summary>The Shiba's pose and line for right now.</summary>
        void UpdateShiba()
        {
            ShibaCard.Visibility = app.Settings.ShowShibaInPanel ? Visibility.Visible : Visibility.Collapsed;
            if (!app.Settings.ShowShibaInPanel) return;
            var (pose, line) = app.Wellbeing.Mood;
            if (shownPose != pose)
            {
                ShibaHost.Content = ShibaArt.CreateSized(pose, 84);
                shownPose = pose;
            }
            ShibaLine.Text = line;
        }

        void ShibaCard_Click(object sender, RoutedEventArgs e) => app.ShowSettings("Breaks & Bedtime");

        void RefreshStatic()
        {
            UpdateShiba();
            var s = app.Settings;
            OffHint.Text = string.IsNullOrWhiteSpace(s.HotkeyDisplaysOff) ? "Click to turn off" : App.PrettyHotkey(s.HotkeyDisplaysOff);
            BuildSwitchButtons();
            MonitorsCard.Visibility = s.ShowBrightness || s.HasInputSwitch ? Visibility.Visible : Visibility.Collapsed;
        }

        void UpdateAwake()
        {
            AwakeToggle.IsChecked = app.Awake.IsOn;
            AwakeStatus.Text = app.Awake.Status;
            FooterText.Text = app.Awake.IsOn ? "The PC won't go to sleep" : "Switchboard";
        }

        // ---------- displays ----------

        async void LoadMonitors()
        {
            int token = ++loadToken;
            if (!app.Settings.ShowBrightness)
            {
                MonitorRows.Children.Clear();
                MonitorStatus.Visibility = Visibility.Collapsed;
                return;
            }
            if (monitors.Count == 0)
            {
                MonitorStatus.Text = "Looking for displays…";
                MonitorStatus.Visibility = Visibility.Visible;
            }

            List<MonitorInfo> list;
            try { list = await Task.Run(() => Monitors.Refresh()); }
            catch (Exception ex) { App.Log("Monitors: " + ex.Message); list = new List<MonitorInfo>(); }
            if (token != loadToken) return;

            monitors = list;
            BuildMonitorRows();
        }

        void BuildMonitorRows()
        {
            MonitorRows.Children.Clear();
            var ddc = monitors.Where(m => m.Ddc).ToList();

            foreach (var m in ddc)
            {
                var mon = m;
                var name = Ui.Text(mon.Name, 11.5, "Text.Secondary");
                name.Margin = new Thickness(0, 8, 0, 5);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.TextWrapping = TextWrapping.NoWrap;
                MonitorRows.Children.Add(name);

                var grid = new Grid();
                var slider = new Slider { Style = Ui.Style("CCSlider"), Value = Math.Max(0, mon.Brightness) };
                slider.ValueChanged += (s, e) => Monitors.QueueBrightness(mon, (int)Math.Round(e.NewValue));
                grid.Children.Add(slider);

                var sun = Ui.Icon("I.Sun", 14, brush: "Slider.Icon");
                sun.HorizontalAlignment = HorizontalAlignment.Left;
                sun.VerticalAlignment = VerticalAlignment.Center;
                sun.Margin = new Thickness(8, 0, 0, 0);
                sun.IsHitTestVisible = false;
                grid.Children.Add(sun);

                MonitorRows.Children.Add(grid);
            }

            if (ddc.Count == 0)
            {
                MonitorStatus.Text = monitors.Count == 0
                    ? "No displays found."
                    : "Brightness isn't available. Turn on DDC/CI in your monitor's on-screen menu.";
                MonitorStatus.Visibility = Visibility.Visible;
            }
            else
            {
                MonitorStatus.Visibility = Visibility.Collapsed;
            }
        }

        // ---------- shortcuts ----------

        void BuildTiles()
        {
            TileHost.Children.Clear();
            foreach (var sc in app.Settings.Shortcuts) TileHost.Children.Add(MakeTile(sc));
            ShortcutsEmpty.Visibility = app.Settings.Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TileHost.Visibility = app.Settings.Shortcuts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        Button MakeTile(ShortcutItem sc)
        {
            var b = new Button { Style = Ui.Style("TileButton"), ToolTip = sc.Target, Margin = new Thickness(2) };
            var stack = new StackPanel();

            FrameworkElement icon;
            var img = ShellIcons.Get(sc.Target);
            if (img != null)
            {
                var image = new Image { Source = img, Width = 44, Height = 44 };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                icon = image;
            }
            else if (ShellIcons.IsUrl(sc.Target))
            {
                icon = Ui.ColorTile("I.Globe", Color.FromRgb(0x5A, 0xC8, 0xFA), Color.FromRgb(0x00, 0x7A, 0xFF), 44, 24);
            }
            else
            {
                icon = Ui.ColorTile("I.Grid", Color.FromRgb(0x8E, 0x8E, 0x93), Color.FromRgb(0x63, 0x63, 0x66), 44, 22);
            }
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(icon);

            var label = Ui.Text(sc.Name, 11);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.TextAlignment = TextAlignment.Center;
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.MaxWidth = 68;
            label.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(label);

            b.Content = stack;
            b.Click += (s, e) => { HidePanel(); app.Launch(sc); };

            var menu = new ContextMenu();
            menu.Items.Add(Ui.Item("Open", () => { HidePanel(); app.Launch(sc); }));
            if (!ShellIcons.IsUrl(sc.Target))
                menu.Items.Add(Ui.Item("Show in File Explorer", () => { HidePanel(); App.Reveal(sc.Target); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(Ui.Item("Rename…", () => WithDialog(() =>
            {
                var r = PromptWindow.Ask(this, "Rename Shortcut", "Name", sc.Name);
                if (r != null && !string.IsNullOrWhiteSpace(r.Value.A)) { sc.Name = r.Value.A.Trim(); app.ShortcutsEdited(); }
            })));
            menu.Items.Add(Ui.Item("Remove", () => app.RemoveShortcut(sc)));
            b.ContextMenu = menu;
            return b;
        }

        void WithDialog(Action a)
        {
            suppressHide = true;
            try { a(); }
            finally { suppressHide = false; }
            if (IsVisible) Activate();
        }

        void AddShortcut_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu();
            menu.Items.Add(Ui.Item("Add App or File…", () => WithDialog(() => ShortcutDialogs.AddFiles(this, app))));
            menu.Items.Add(Ui.Item("Add Folder…", () => WithDialog(() => ShortcutDialogs.AddFolder(this, app))));
            menu.Items.Add(Ui.Item("Add Website…", () => WithDialog(() => ShortcutDialogs.AddWebsite(this, app))));
            menu.Items.Add(new Separator());
            menu.Items.Add(Ui.Item("Edit Shortcuts…", () => app.ShowSettings("Shortcuts")));
            Ui.ShowMenu(menu, (UIElement)sender);
        }

        void Shortcuts_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = ShortcutDialogs.CanAccept(e.Data) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        }

        void Shortcuts_Drop(object sender, DragEventArgs e)
        {
            ShortcutDialogs.AcceptDrop(e.Data, app);
            e.Handled = true;
        }

        // ---------- buttons ----------

        void OffButton_Click(object sender, RoutedEventArgs e)
        {
            HidePanel();
            app.Power.TurnOff();
        }

        void AwakeToggle_Click(object sender, RoutedEventArgs e)
        {
            app.ToggleAwake();
            UpdateAwake();
        }

        void AwakeMore_Click(object sender, RoutedEventArgs e)
        {
            var awake = app.Awake;
            var menu = new ContextMenu();
            foreach (var d in KeepAwake.Durations)
            {
                var opt = d;
                bool current = awake.IsOn && awake.ActiveMinutes == opt.Minutes;
                menu.Items.Add(Ui.Item(opt.Label, () => { awake.Start(opt.Minutes); UpdateAwake(); }, current));
            }
            menu.Items.Add(new Separator());
            var keepDisplays = Ui.Item("Keep Displays On Too", () =>
            {
                app.Settings.KeepDisplaysOn = !app.Settings.KeepDisplaysOn;
                app.SaveSettings();
                awake.Reapply();
            }, app.Settings.KeepDisplaysOn);
            menu.Items.Add(keepDisplays);
            if (awake.IsOn)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Ui.Item("Turn Off Keep Awake", () => { awake.Stop(); UpdateAwake(); }));
            }
            Ui.ShowMenu(menu, AwakeMore);
        }

        void BuildSwitchButtons()
        {
            SwitchButtons.Children.Clear();
            foreach (var pc in app.Settings.SwitchablePcs.ToList())
            {
                var circle = new Grid { Width = 28, Height = 28 };
                var dot = new System.Windows.Shapes.Ellipse();
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Circle.Off");
                circle.Children.Add(dot);
                circle.Children.Add(new Glyph { Data = (Geometry)FindResource("I.Switch"), Size = 13 });

                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(circle);
                content.Children.Add(new TextBlock { Text = "Switch Displays to " + pc.Name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });

                var button = new Button { Style = (Style)FindResource("RowButton"), Content = content };
                var target = pc;
                button.Click += (s, e) => app.SwitchInputs(target);
                SwitchButtons.Children.Add(button);
            }
            SwitchButtons.Visibility = SwitchButtons.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void Settings_Click(object sender, RoutedEventArgs e) => app.ShowSettings(null);
    }

    /// <summary>Add-shortcut dialogs and drag-and-drop, shared by the panel and Settings.</summary>
    internal static class ShortcutDialogs
    {
        public static void AddFiles(Window owner, App app)
        {
            var d = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose Apps or Files",
                Multiselect = true,
                DereferenceLinks = false,
                Filter = "Apps and shortcuts|*.exe;*.lnk;*.url;*.bat;*.cmd;*.ps1;*.hip;*.hipnc;*.drp|All files|*.*",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            };
            if (d.ShowDialog(owner) == true)
                foreach (var f in d.FileNames) app.AddShortcut(f);
        }

        public static void AddFolder(Window owner, App app)
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Choose Folders", Multiselect = true };
            if (d.ShowDialog(owner) == true)
                foreach (var f in d.FolderNames) app.AddShortcut(f);
        }

        public static void AddWebsite(Window owner, App app)
        {
            var r = PromptWindow.Ask(owner, "Add Website", "Address", "https://", "Name (optional)", "");
            if (r == null) return;
            string url = (r.Value.A ?? "").Trim();
            if (url.Length == 0 || url == "https://") return;
            if (!url.Contains("://")) url = "https://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out _)) return;
            app.AddShortcut(url, r.Value.B);
        }

        public static bool CanAccept(IDataObject data) =>
            data.GetDataPresent(DataFormats.FileDrop) || UrlFrom(data) != null;

        public static void AcceptDrop(IDataObject data, App app)
        {
            if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (var f in files) app.AddShortcut(f);
                return;
            }
            var url = UrlFrom(data);
            if (url != null) app.AddShortcut(url);
        }

        static string UrlFrom(IDataObject data)
        {
            try
            {
                if (data.GetDataPresent(DataFormats.UnicodeText) && data.GetData(DataFormats.UnicodeText) is string t)
                {
                    t = t.Trim();
                    if (ShellIcons.IsUrl(t) && !t.Contains('\n')) return t;
                }
            }
            catch { }
            return null;
        }
    }
}
