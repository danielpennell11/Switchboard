using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Switchboard
{
    /// <summary>Apple-style light and dark palettes, swapped live when Windows changes theme.</summary>
    internal static class Theme
    {
        static string mode = "System";
        public static bool IsDark { get; private set; }
        public static event Action Changed;

        public static void Apply(string newMode)
        {
            mode = string.IsNullOrEmpty(newMode) ? "System" : newMode;
            Refresh();
        }

        public static void Refresh()
        {
            IsDark = mode == "Dark" || (mode != "Light" && AppsDark());
            var r = Application.Current.Resources;

            void Set(string key, uint argb)
            {
                var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
                b.Freeze();
                r[key] = b;
            }

            if (IsDark)
            {
                Set("Panel.Tint", 0x30121214);
                Set("Panel.Solid", 0xFA232325);
                Set("Window.Solid", 0xFF1C1C1E);
                Set("Content.Bg", 0xFF1C1C1E);
                Set("Sidebar.Solid", 0xFF262628);
                Set("Sidebar.Hover", 0x14FFFFFF);
                Set("Group.Bg", 0xFF2C2C2E);
                Set("Card.Bg", 0x1FFFFFFF);
                Set("Card.Hover", 0x2EFFFFFF);
                Set("Card.Border", 0x14FFFFFF);
                Set("Circle.Off", 0x33FFFFFF);
                Set("Circle.Hover", 0x47FFFFFF);
                Set("Accent", 0xFF0A84FF);
                Set("Accent.Hover", 0xFF3395FF);
                Set("Text.Primary", 0xFFFFFFFF);
                Set("Text.Secondary", 0x99EBEBF5);
                Set("Text.Tertiary", 0x4DEBEBF5);
                Set("Separator", 0x1FFFFFFF);
                Set("Control.Bg", 0x1FFFFFFF);
                Set("Control.Hover", 0x2EFFFFFF);
                Set("Control.Border", 0x1AFFFFFF);
                Set("Switch.Off", 0xFF39393D);
                Set("Switch.On", 0xFF30D158);
                Set("Slider.Track", 0x26FFFFFF);
                Set("Slider.Fill", 0xFFFFFFFF);
                Set("Slider.Icon", 0xFF8E8E93);
                Set("Menu.Bg", 0xF72A2A2C);
                Set("Menu.Border", 0x26FFFFFF);
                Set("Tile.Hover", 0x1AFFFFFF);
                Set("Scroll.Thumb", 0x4DFFFFFF);
            }
            else
            {
                Set("Panel.Tint", 0x40F5F5F7);
                Set("Panel.Solid", 0xFAF2F2F5);
                Set("Window.Solid", 0xFFF5F5F7);
                Set("Content.Bg", 0xFFF5F5F7);
                Set("Sidebar.Solid", 0xFFE8E8ED);
                Set("Sidebar.Hover", 0x0F000000);
                Set("Group.Bg", 0xFFFFFFFF);
                Set("Card.Bg", 0x99FFFFFF);
                Set("Card.Hover", 0xD9FFFFFF);
                Set("Card.Border", 0x14000000);
                Set("Circle.Off", 0x1A000000);
                Set("Circle.Hover", 0x29000000);
                Set("Accent", 0xFF007AFF);
                Set("Accent.Hover", 0xFF1A88FF);
                Set("Text.Primary", 0xFF1D1D1F);
                Set("Text.Secondary", 0x993C3C43);
                Set("Text.Tertiary", 0x4D3C3C43);
                Set("Separator", 0x1A000000);
                Set("Control.Bg", 0xFFFFFFFF);
                Set("Control.Hover", 0xFFF2F2F2);
                Set("Control.Border", 0x24000000);
                Set("Switch.Off", 0xFFE3E3E8);
                Set("Switch.On", 0xFF34C759);
                Set("Slider.Track", 0x1F000000);
                Set("Slider.Fill", 0xFFFFFFFF);
                Set("Slider.Icon", 0xFF8E8E93);
                Set("Menu.Bg", 0xF7F6F6F8);
                Set("Menu.Border", 0x1F000000);
                Set("Tile.Hover", 0x12000000);
                Set("Scroll.Thumb", 0x4D000000);
            }

            Changed?.Invoke();
        }

        static int ReadDword(string name, int fallback)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (k?.GetValue(name) is int v) return v;
            }
            catch { }
            return fallback;
        }

        public static bool AppsDark() => ReadDword("AppsUseLightTheme", 1) == 0;
        public static bool TaskbarDark() => ReadDword("SystemUsesLightTheme", 0) == 0;
    }

    /// <summary>Windows 11 frosted glass (Acrylic / Mica) and rounded corners.</summary>
    internal static class Glass
    {
        public const int Mica = 2, Acrylic = 3;

        public static bool Supported => Environment.OSVersion.Version.Build >= 22621;

        /// <summary>Returns true when the backdrop is active.</summary>
        public static bool Apply(Window w, int backdrop, bool enable)
        {
            IntPtr hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return false;

            int dark = Theme.IsDark ? 1 : 0;
            Native.DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, 4);
            int corner = 2; // DWMWCP_ROUND
            Native.DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref corner, 4);

            var src = HwndSource.FromHwnd(hwnd);
            if (!enable || !Supported)
            {
                int none = 1;
                Native.DwmSetWindowAttribute(hwnd, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, ref none, 4);
                if (src?.CompositionTarget != null)
                    src.CompositionTarget.BackgroundColor = Theme.IsDark ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Color.FromRgb(0xF5, 0xF5, 0xF7);
                return false;
            }

            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new Native.MARGINS { L = -1, R = -1, T = -1, B = -1 };
            Native.DwmExtendFrameIntoClientArea(hwnd, ref m);
            int b = backdrop;
            return Native.DwmSetWindowAttribute(hwnd, 38, ref b, 4) == 0;
        }

        public static void DarkTitleBar(Window w)
        {
            IntPtr hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = Theme.IsDark ? 1 : 0;
            Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
        }
    }
}
