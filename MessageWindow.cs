using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Switchboard
{
    /// <summary>
    /// Hidden window that receives hotkeys, display power changes and theme changes,
    /// and is the window the "turn off displays" command is sent to.
    /// </summary>
    internal sealed class MessageWindow : IDisposable
    {
        readonly HwndSource source;
        IntPtr powerNotify;

        public IntPtr Handle => source.Handle;

        public event Action<int> Hotkey;
        /// <summary>0 = off, 1 = on, 2 = dimmed.</summary>
        public event Action<int> DisplayState;
        public event Action DisplaysChanged;
        public event Action ThemeChanged;

        public MessageWindow()
        {
            var p = new HwndSourceParameters("SwitchboardMessages")
            {
                Width = 0,
                Height = 0,
                PositionX = -32000,
                PositionY = -32000,
                WindowStyle = unchecked((int)0x80000000),   // WS_POPUP, never shown
                ExtendedWindowStyle = 0x00000080,          // WS_EX_TOOLWINDOW
            };
            source = new HwndSource(p);
            source.AddHook(WndProc);

            var guid = Native.GUID_CONSOLE_DISPLAY_STATE;
            powerNotify = Native.RegisterPowerSettingNotification(source.Handle, ref guid, 0 /* DEVICE_NOTIFY_WINDOW_HANDLE */);
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (msg)
            {
                case Native.WM_HOTKEY:
                    Hotkey?.Invoke(wParam.ToInt32());
                    handled = true;
                    break;

                case Native.WM_POWERBROADCAST:
                    if (wParam.ToInt32() == Native.PBT_POWERSETTINGCHANGE && lParam != IntPtr.Zero)
                    {
                        // POWERBROADCAST_SETTING: GUID (16 bytes), DWORD DataLength, then the data.
                        var guid = Marshal.PtrToStructure<Guid>(lParam);
                        if (guid == Native.GUID_CONSOLE_DISPLAY_STATE)
                        {
                            int state = Marshal.ReadInt32(lParam, 20);
                            DisplayState?.Invoke(state);
                        }
                    }
                    break;

                case Native.WM_DISPLAYCHANGE:
                    DisplaysChanged?.Invoke();
                    break;

                case Native.WM_SETTINGCHANGE:
                    if (lParam != IntPtr.Zero)
                    {
                        string area = null;
                        try { area = Marshal.PtrToStringUni(lParam); } catch { }
                        if (area == "ImmersiveColorSet") ThemeChanged?.Invoke();
                    }
                    break;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (powerNotify != IntPtr.Zero)
            {
                Native.UnregisterPowerSettingNotification(powerNotify);
                powerNotify = IntPtr.Zero;
            }
            source.RemoveHook(WndProc);
            source.Dispose();
        }
    }
}
