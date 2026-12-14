using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using WF = System.Windows.Forms;

namespace Switchboard
{
    /// <summary>
    /// A small, gentle reminder in the corner above the tray: the Shiba, a line or two, two buttons.
    /// Never takes focus from what you're doing, and fades away on its own after a minute.
    /// </summary>
    internal sealed class ReminderCard : Window
    {
        static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(60);

        readonly Border root;
        readonly TranslateTransform slide = new TranslateTransform();
        readonly DispatcherTimerLite autoHide;
        readonly TextBlock previewTag;

        /// <summary>Shown from Settings as a preview: marked as such, nothing else changes.</summary>
        public bool Preview { set => previewTag.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

        /// <param name="snoozes">Choices for a Snooze button's menu (label, minutes); none means no Snooze button.</param>
        public ReminderCard(ShibaPose pose, string title, string text, (string Label, Action Click) primary, (string Label, Action Click) secondary,
                            IReadOnlyList<(string Label, int Minutes)> snoozes = null, Action<int> onSnooze = null)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Background = Brushes.Transparent;
            FontFamily = (FontFamily)FindResource("UiFont");
            FontSize = 13;
            SetResourceReference(ForegroundProperty, "Text.Primary");
            UseLayoutRounding = true;
            Left = -32000;
            Top = -32000;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                GlassFrameThickness = new Thickness(-1),
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false,
            });

            var shiba = new ShibaView(pose, 104);
            shiba.VerticalAlignment = VerticalAlignment.Center;
            shiba.Margin = new Thickness(0, 0, 14, 0);

            var words = new StackPanel { Width = 220, VerticalAlignment = VerticalAlignment.Center };
            var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
            words.Children.Add(heading);
            var body = Ui.Text(text, 12, "Text.Secondary");
            body.TextWrapping = TextWrapping.Wrap;
            body.Margin = new Thickness(0, 3, 0, 0);
            words.Children.Add(body);
            previewTag = Ui.Text("Preview", 11, "Text.Secondary");
            previewTag.FontStyle = FontStyles.Italic;
            previewTag.Margin = new Thickness(0, 4, 0, 0);
            previewTag.Visibility = Visibility.Collapsed;
            words.Children.Add(previewTag);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            if (snoozes != null && snoozes.Count > 0) buttons.Children.Add(SnoozeButton(snoozes, onSnooze));
            var second = Ui.Pill(secondary.Label, () => { secondary.Click?.Invoke(); HideCard(); }, primary: false);
            if (buttons.Children.Count > 0) second.Margin = new Thickness(8, 0, 0, 0);
            var first = Ui.Pill(primary.Label, () => { HideCard(); primary.Click?.Invoke(); });
            first.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(second);
            buttons.Children.Add(first);

            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(shiba);
            top.Children.Add(words);
            var stack = new StackPanel();
            stack.Children.Add(top);
            stack.Children.Add(buttons);

            root = new Border
            {
                Padding = new Thickness(16, 14, 14, 12),
                Child = stack,
                Opacity = 0,
                RenderTransform = slide,
            };
            root.SetResourceReference(Border.BackgroundProperty, "Panel.Solid");
            Content = root;

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                ex |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;   // never steals focus, no taskbar/Alt+Tab entry
                Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
                bool glass = Glass.Apply(this, Glass.Acrylic, ((App)Application.Current).Settings.UseGlass);
                root.SetResourceReference(Border.BackgroundProperty, glass ? "Panel.Tint" : "Panel.Solid");
            };
            SizeChanged += (s, e) => Place();

            autoHide = new DispatcherTimerLite(ShowFor, HideCard);
        }

        /// <summary>"Snooze ⌄": opens a menu of times. The card waits while the menu is open.</summary>
        Button SnoozeButton(IReadOnlyList<(string Label, int Minutes)> snoozes, Action<int> onSnooze)
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock { Text = "Snooze", VerticalAlignment = VerticalAlignment.Center });
            var chevron = Ui.Icon("I.ChevronDown", 10);
            chevron.Margin = new Thickness(5, 1, 0, 0);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            label.Children.Add(chevron);
            var button = new Button { Style = Ui.Style("SecondaryButton"), Content = label };

            var menu = new ContextMenu();
            foreach (var (text, minutes) in snoozes)
                menu.Items.Add(Ui.Item(text, () => { onSnooze?.Invoke(minutes); HideCard(); }));
            menu.Opened += (s, e) => autoHide.Stop();
            menu.Closed += (s, e) => { if (IsVisible) autoHide.Start(); };
            button.Click += (s, e) =>
            {
                menu.PlacementTarget = button;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;   // the card sits at the bottom of the screen
                menu.IsOpen = true;
            };
            SnoozeMenu = menu;
            return button;
        }

        /// <summary>The Snooze menu, if the card has one (for tests and the harness).</summary>
        internal ContextMenu SnoozeMenu { get; private set; }

        public void ShowCard()
        {
            Show();
            UpdateLayout();
            Place();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
            root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            autoHide.Start();
        }

        public void HideCard()
        {
            autoHide.Stop();
            if (!IsVisible) return;
            var fade = new DoubleAnimation(root.Opacity, 0, TimeSpan.FromMilliseconds(220));
            fade.Completed += (s, e) => Close();
            root.BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>Bottom-right of the main display's work area, like Windows' own notifications.</summary>
        void Place()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var screen = WF.Screen.PrimaryScreen;
            if (screen == null) return;
            var wa = screen.WorkingArea;
            var corner = new Native.POINT { X = wa.Right - 1, Y = wa.Bottom - 1 };
            double scale = Native.ScaleAt(corner);
            int w = (int)Math.Ceiling(ActualWidth * scale), h = (int)Math.Ceiling(ActualHeight * scale), m = (int)Math.Round(14 * scale);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, wa.Right - w - m, wa.Bottom - h - m, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        /// <summary>A one-shot timer on the UI thread.</summary>
        sealed class DispatcherTimerLite
        {
            readonly System.Windows.Threading.DispatcherTimer t;
            public DispatcherTimerLite(TimeSpan after, Action action)
            {
                t = new System.Windows.Threading.DispatcherTimer { Interval = after };
                t.Tick += (s, e) => { t.Stop(); action(); };
            }
            public void Start() { t.Stop(); t.Start(); }
            public void Stop() => t.Stop();
        }
    }
}
