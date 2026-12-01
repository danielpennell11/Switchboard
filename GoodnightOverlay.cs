using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WF = System.Windows.Forms;

namespace Switchboard
{
    /// <summary>
    /// The "Goodnight, <name>" moment: every display dims, the message fades in on the
    /// main display, then everything fades to black just before the displays switch off.
    /// A key press or click while it's showing cancels the turn-off.
    ///
    /// Performance: the dimming is done by plain black windows whose transparency is
    /// faded by the GPU compositor (no per-pixel redraws), and only the small message
    /// window uses per-pixel transparency. All windows are created once, warmed up
    /// shortly after startup, and reused.
    /// </summary>
    internal static class GoodnightOverlay
    {
        const double DimLevel = 0.6;
        const int InMs = 450, HoldMs = 1300, BlackMs = 380, AwayMs = 260;

        static readonly List<DimWindow> dims = new List<DimWindow>();
        static TextWindow text;
        static string screensKey;
        static bool playing;

        public static string Message(string name)
        {
            name = (name ?? "").Trim();
            return name.Length == 0 ? "Goodnight" : "Goodnight, " + name;
        }

        public static bool IsShowing => dims.Any(d => d.IsVisible);

        /// <summary>Builds and renders everything once, invisibly, so the first real use is smooth.</summary>
        public static async void Warmup()
        {
            if (playing) return;
            try
            {
                Ensure();
                // Only create the full-screen black windows; don't show them. Even fully transparent,
                // a window covering a whole display can make some GPUs/monitors switch modes,
                // which shows up as a brief black flash.
                foreach (var d in dims) d.SetDim(0);
                text.SetMessage("Goodnight", false);
                text.SetProgress(0, 0.96);
                text.Show();
                text.Center();
                await Task.Delay(400);
                if (!playing) Hide();
            }
            catch (Exception ex) { App.Log("Goodnight warm-up: " + ex.Message); }
        }

        static void Ensure()
        {
            var screens = WF.Screen.AllScreens;
            string key = string.Join(";", screens.Select(s => s.Bounds.ToString() + (s.Primary ? "*" : "")));
            if (key == screensKey && text != null && dims.Count == screens.Length) return;

            foreach (var d in dims) { try { d.Close(); } catch { } }
            dims.Clear();
            try { text?.Close(); } catch { }

            foreach (var s in screens) dims.Add(new DimWindow(s.Bounds));
            var primary = WF.Screen.PrimaryScreen ?? screens[0];
            text = new TextWindow(primary.Bounds);
            screensKey = key;
        }

        /// <summary>
        /// Returns true when the displays should now turn off,
        /// false if it was cancelled (or this was only a preview).
        /// </summary>
        public static async Task<bool> Play(string name, bool preview = false)
        {
            if (playing) return false;
            playing = true;
            bool cancelled = false;
            InputWatch watch = null;
            double dim = 0, fade = 0;
            try
            {
                Ensure();
                foreach (var d in dims) { d.SetDim(0); d.Show(); }
                text.SetMessage(Message(name), preview);
                text.SetProgress(0, 0.96);
                text.Show();
                text.Center();
                text.BringToTop();

                // Only a deliberate key press or click cancels. Mouse movement doesn't.
                watch = new InputWatch(() => cancelled = true);

                await Animate(InMs, () => cancelled, t =>
                {
                    dim = DimLevel * EaseOut(t);
                    fade = EaseOut(Math.Min(1, t * 1.2));
                    foreach (var d in dims) d.SetDim(dim);
                    text.SetProgress(fade, 0.96 + 0.04 * EaseOut(t));
                });
                if (!cancelled) await Wait(HoldMs, () => cancelled);

                if (cancelled || preview)
                {
                    await AnimateAway(dim, fade);
                    return false;
                }

                // Fade to black so the switch-off feels smooth instead of abrupt.
                await Animate(BlackMs, () => cancelled, t =>
                {
                    double e = EaseIn(t);
                    dim = DimLevel + (1 - DimLevel) * e;
                    fade = 1 - e;
                    foreach (var d in dims) d.SetDim(dim);
                    text.SetProgress(fade, 1);
                });
                if (cancelled)
                {
                    await AnimateAway(dim, fade);
                    return false;
                }
                text.Hide(); // the black dim windows stay up until the displays are off
                return true;
            }
            catch (Exception ex)
            {
                App.Log("Goodnight overlay: " + ex);
                Hide();
                return !cancelled && !preview;
            }
            finally
            {
                watch?.Dispose();
                playing = false;
            }
        }

        static async Task AnimateAway(double dimFrom, double fadeFrom)
        {
            await Animate(AwayMs, () => false, t =>
            {
                double e = EaseOut(t);
                foreach (var d in dims) d.SetDim(dimFrom * (1 - e));
                text.SetProgress(fadeFrom * (1 - e), 1 + 0.03 * e);
            });
            Hide();
        }

        /// <summary>Hides everything (the windows are kept for next time).</summary>
        public static void Hide()
        {
            foreach (var d in dims) { try { d.SetDim(0); d.Hide(); } catch { } }
            try { text?.Hide(); } catch { }
        }

        // ---------- frame-synced animation ----------

        static Task Animate(int ms, Func<bool> abort, Action<double> step)
        {
            var tcs = new TaskCompletionSource<bool>();
            var sw = Stopwatch.StartNew();
            EventHandler handler = null;
            handler = (s, e) =>
            {
                double t = Math.Min(1.0, sw.Elapsed.TotalMilliseconds / ms);
                step(t);
                if (t >= 1.0 || abort())
                {
                    CompositionTarget.Rendering -= handler;
                    tcs.TrySetResult(true);
                }
            };
            CompositionTarget.Rendering += handler;
            return tcs.Task;
        }

        static async Task Wait(int ms, Func<bool> cancelled)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end && !cancelled()) await Task.Delay(30);
        }

        static double EaseOut(double t) => 1 - Math.Pow(1 - t, 3);
        static double EaseIn(double t) => 1 - Math.Cos(t * Math.PI / 2);

        static void MakeClickThrough(Window w)
        {
            IntPtr hwnd = new WindowInteropHelper(w).Handle;
            long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
            ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_LAYERED;
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        }

        // ---------- windows ----------

        /// <summary>Plain black full-screen window; the compositor fades it, so it costs almost nothing.</summary>
        sealed class DimWindow : Window
        {
            readonly System.Drawing.Rectangle bounds;
            IntPtr hwnd;
            byte lastAlpha = 255;

            public DimWindow(System.Drawing.Rectangle bounds)
            {
                this.bounds = bounds;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                AllowsTransparency = false;
                Background = Brushes.Black;
                ShowInTaskbar = false;
                ShowActivated = false;
                Topmost = true;
                Focusable = false;
                Left = -32000;
                Top = -32000;
                Width = 10;
                Height = 10;

                SourceInitialized += (s, e) =>
                {
                    hwnd = new WindowInteropHelper(this).Handle;
                    MakeClickThrough(this);
                    SetDim(0);
                    Place();
                };
                DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Place));
                IsVisibleChanged += (s, e) => { if (IsVisible) Place(); };
            }

            void Place()
            {
                if (hwnd == IntPtr.Zero) return;
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
            }

            public void SetDim(double level)
            {
                if (hwnd == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();
                byte a = (byte)Math.Round(Math.Clamp(level, 0, 1) * 255);
                if (a == lastAlpha) return;
                lastAlpha = a;
                Native.SetLayeredWindowAttributes(hwnd, 0, a, Native.LWA_ALPHA);
            }
        }

        /// <summary>Small transparent window holding the sleeping Shiba and the message, centred on the main display.</summary>
        sealed class TextWindow : Window
        {
            readonly System.Drawing.Rectangle screen;
            readonly StackPanel content;
            readonly TextBlock title, hint;
            readonly ScaleTransform scale = new ScaleTransform(0.96, 0.96);
            IntPtr hwnd;

            public TextWindow(System.Drawing.Rectangle primaryBounds)
            {
                screen = primaryBounds;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                AllowsTransparency = true;
                Background = Brushes.Transparent;
                ShowInTaskbar = false;
                ShowActivated = false;
                Topmost = true;
                Focusable = false;
                SizeToContent = SizeToContent.WidthAndHeight;
                Left = -32000;
                Top = -32000;
                UseLayoutRounding = true;

                content = new StackPanel
                {
                    Margin = new Thickness(60, 40, 60, 40),
                    Opacity = 0,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = scale,
                };

                var shiba = new SleepingShiba(300) { HorizontalAlignment = HorizontalAlignment.Center };
                content.Children.Add(shiba);
                IsVisibleChanged += (s, e) => { if (IsVisible) shiba.StartZs(); else shiba.StopZs(); };

                title = new TextBlock
                {
                    FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
                    FontSize = 76,
                    FontWeight = FontWeights.Light,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 22, 0, 0),
                };
                content.Children.Add(title);

                hint = new TextBlock
                {
                    FontFamily = (FontFamily)Application.Current.FindResource("UiFont"),
                    FontSize = 15,
                    Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 18, 0, 0),
                };
                content.Children.Add(hint);
                Content = content;

                SourceInitialized += (s, e) =>
                {
                    hwnd = new WindowInteropHelper(this).Handle;
                    MakeClickThrough(this);
                    // Move onto the main display first so WPF picks up its scaling.
                    Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, screen.X + screen.Width / 2, screen.Y + screen.Height / 2, 0, 0,
                        Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                };
                SizeChanged += (s, e) => Center();
                DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Center));
            }

            public void SetMessage(string message, bool preview)
            {
                title.Text = message;
                hint.Text = preview ? "Preview" : "Press any key to cancel";
            }

            public void SetProgress(double opacity, double s)
            {
                content.Opacity = opacity;
                scale.ScaleX = scale.ScaleY = s;
            }

            public void Center()
            {
                if (hwnd == IntPtr.Zero || !Native.GetWindowRect(hwnd, out var r)) return;
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                int x = screen.X + (screen.Width - w) / 2;
                int y = screen.Y + (screen.Height - h) / 2 - screen.Height / 20; // a touch above centre
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }

            public void BringToTop()
            {
                if (hwnd != IntPtr.Zero)
                    Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
            }
        }
    }
}
