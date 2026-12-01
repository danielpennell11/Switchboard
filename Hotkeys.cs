using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace Switchboard
{
    internal static class Hotkeys
    {
        public const uint MOD_NOREPEAT = 0x4000;

        /// <summary>Parses "Ctrl+Alt+End". ModifierKeys values match RegisterHotKey's MOD_* bits.</summary>
        public static bool TryParse(string text, out ModifierKeys mods, out Key key)
        {
            mods = ModifierKeys.None;
            key = Key.None;
            if (string.IsNullOrWhiteSpace(text)) return false;

            var parts = text.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                bool last = i == parts.Length - 1;
                switch (p.ToLowerInvariant())
                {
                    case "ctrl":
                    case "control": mods |= ModifierKeys.Control; continue;
                    case "alt": mods |= ModifierKeys.Alt; continue;
                    case "shift": mods |= ModifierKeys.Shift; continue;
                    case "win":
                    case "windows": mods |= ModifierKeys.Windows; continue;
                }
                if (!last) return false;
                if (p.Length == 1 && char.IsDigit(p[0])) p = "D" + p;
                if (!Enum.TryParse(p, true, out key)) return false;
            }
            return key != Key.None;
        }

        public static string Format(ModifierKeys mods, Key key)
        {
            var parts = new List<string>();
            if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");   // Windows' own order: Win + Ctrl + Alt + Shift
            if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            parts.Add(KeyName(key));
            return string.Join("+", parts);
        }

        static string KeyName(Key k)
        {
            if (k >= Key.D0 && k <= Key.D9) return ((int)(k - Key.D0)).ToString();
            switch (k)
            {
                case Key.Next: return "PageDown";
                case Key.Prior: return "PageUp";
                case Key.Return: return "Enter";
            }
            return k.ToString();
        }

        public static bool Register(IntPtr hwnd, int id, string text)
        {
            Native.UnregisterHotKey(hwnd, id);
            if (!TryParse(text, out var mods, out var key)) return true; // empty = nothing to register
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            return Native.RegisterHotKey(hwnd, id, (uint)mods | MOD_NOREPEAT, vk);
        }
    }
}
