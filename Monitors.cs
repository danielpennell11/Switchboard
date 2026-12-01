using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Switchboard
{
    internal sealed class MonitorInfo
    {
        public string Key = "";
        public string Name = "";
        /// <summary>Windows display name, e.g. \.\DISPLAY1.</summary>
        public string Device = "";
        /// <summary>How the monitor is cabled to this PC, as a standard input code (0x0F DisplayPort, 0x11 HDMI), or 0.</summary>
        public int CableInput;
        /// <summary>The input the monitor reported when last read: 0 = it says 0 (LG 27UN500 does), -1 = no answer.</summary>
        public int ReportedInput = -1;
        public IntPtr Handle;
        public bool Ddc;
        public int Brightness = -1;
        public int MaxBrightness = 100;
        internal bool Disposed;

        // brightness write queue
        internal int Pending = -1;
        internal bool Writing;
        internal readonly object Gate = new object();

        /// <summary>LG monitors (EDID maker "GSM") get LG's own input command as well.</summary>
        public bool IsLg => Key.IndexOf("#GSM", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Talks to monitors over DDC/CI (the same channel as their on-screen menu buttons).</summary>
    internal static class Monitors
    {
        static readonly object Io = new object();
        static List<MonitorInfo> current = new List<MonitorInfo>();

        public static readonly (int Code, string Name)[] CommonInputs =
        {
            (0x0F, "DisplayPort 1"),
            (0x10, "DisplayPort 2"),
            (0x11, "HDMI 1"),
            (0x12, "HDMI 2"),
            (0x1B, "USB-C"),
            (0x03, "DVI 1"),
            (0x04, "DVI 2"),
            (0x01, "VGA"),
        };

        public static string InputName(int code)
        {
            foreach (var c in CommonInputs) if (c.Code == code) return c.Name;
            switch (code)
            {
                case 0x02: return "VGA 2";
                case 0x13: return "HDMI 3";
                case 0x19: return "USB-C 2";
                case 0x0E: return "Component";
            }
            return "Input 0x" + code.ToString("X2");
        }

        sealed class TargetName { public string Friendly; public string Path; public uint Technology; }

        public static List<MonitorInfo> Current
        {
            get { lock (Io) return current.ToList(); }
        }

        /// <summary>Re-enumerates every display. Slow (DDC/CI); call off the UI thread.</summary>
        public static List<MonitorInfo> Refresh()
        {
            lock (Io)
            {
                ReleaseLocked();
                var result = new List<MonitorInfo>();
                var names = TargetNames();

                var hmons = new List<IntPtr>();
                Native.MonitorEnumProc proc = (h, dc, r, d) => { hmons.Add(h); return true; };
                Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
                GC.KeepAlive(proc);

                int n = 0;
                foreach (var hm in hmons)
                {
                    var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
                    Native.GetMonitorInfo(hm, ref mi);
                    names.TryGetValue(mi.szDevice ?? "", out var targets);

                    if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hm, out uint count) || count == 0) continue;
                    var arr = new Native.PHYSICAL_MONITOR[count];
                    if (!Native.GetPhysicalMonitorsFromHMONITOR(hm, count, arr)) continue;

                    for (int i = 0; i < count; i++)
                    {
                        n++;
                        var t = targets != null && i < targets.Count ? targets[i] : null;
                        var m = new MonitorInfo { Handle = arr[i].hPhysicalMonitor, Device = mi.szDevice ?? "" };
                        if (t != null) m.CableInput = t.Technology switch
                        {
                            5 => 0x11,          // HDMI
                            10 or 11 => 0x0F,   // DisplayPort
                            4 => 0x03,          // DVI
                            0 => 0x01,          // VGA
                            _ => 0,
                        };

                        string desc = arr[i].szPhysicalMonitorDescription;
                        if (t != null && !string.IsNullOrWhiteSpace(t.Friendly)) m.Name = t.Friendly.Trim();
                        else if (!string.IsNullOrWhiteSpace(desc) && !desc.Contains("Generic")) m.Name = desc.Trim();
                        else m.Name = "Display " + n;

                        m.Key = t != null && !string.IsNullOrWhiteSpace(t.Path) ? t.Path : (mi.szDevice + "#" + i);

                        if (ReadVcp(m.Handle, 0x10, out uint cur, out uint max) && max > 0)
                        {
                            m.Ddc = true;
                            m.MaxBrightness = (int)max;
                            m.Brightness = (int)Math.Round(cur * 100.0 / max);
                            m.ReportedInput = ReadVcp(m.Handle, 0x60, out uint input, out _) ? (int)(input & 0xFF) : -1;
                        }
                        result.Add(m);
                    }
                }

                // Two identical monitors: "LG ULTRAFINE" and "LG ULTRAFINE (2)"
                foreach (var g in result.GroupBy(x => x.Name).Where(g => g.Count() > 1))
                {
                    int k = 1;
                    foreach (var m in g) { if (k > 1) m.Name += " (" + k + ")"; k++; }
                }

                current = result;
                return result.ToList();
            }
        }

        static bool ReadVcp(IntPtr h, byte code, out uint cur, out uint max)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (Native.GetVCPFeatureAndVCPFeatureReply(h, code, IntPtr.Zero, out cur, out max)) return true;
                System.Threading.Thread.Sleep(40);
            }
            cur = max = 0;
            return false;
        }

        public static void QueueBrightness(MonitorInfo m, int percent)
        {
            lock (m.Gate)
            {
                m.Pending = Math.Clamp(percent, 0, 100);
                if (m.Writing) return;
                m.Writing = true;
            }
            Task.Run(async () =>
            {
                while (true)
                {
                    int v;
                    lock (m.Gate)
                    {
                        if (m.Pending < 0) { m.Writing = false; return; }
                        v = m.Pending;
                        m.Pending = -1;
                    }
                    SetBrightness(m, v);
                    await Task.Delay(60);
                }
            });
        }

        public static bool SetBrightness(MonitorInfo m, int percent)
        {
            lock (Io)
            {
                if (m.Disposed || !m.Ddc) return false;
                uint v = (uint)Math.Round(percent / 100.0 * m.MaxBrightness);
                bool ok = Native.SetVCPFeature(m.Handle, 0x10, v);
                if (ok) m.Brightness = percent;
                return ok;
            }
        }

        /// <summary>
        /// Whether to also send LG's own input command. Only for LG monitors that don't report their
        /// input properly (27UN500 says 0): those ignore the standard command. LG monitors that do report
        /// it (24UD58) obey the standard command, and LG's command confuses them (see <see cref="MonitorConfig.LgCommand"/>).
        /// </summary>
        public static bool NeedsLgCommand(MonitorInfo m, MonitorConfig cfg)
        {
            if (!m.IsLg) return false;
            if (cfg?.LgCommand is bool known) return known;
            return m.ReportedInput == 0; // says 0: the standard command won't work. No answer (-1): don't guess.
        }

        /// <summary>
        /// Records what a reading showed about the monitor, so the choice holds when it can't be read later.
        /// Deliberately one-way: once a monitor has reported a real input it never gets LG's command again,
        /// even if a later reading comes back as 0. Only the user can turn it back on (Settings › Displays).
        /// </summary>
        public static void Learn(MonitorInfo m, MonitorConfig cfg, int reported)
        {
            if (!m.IsLg || cfg == null || cfg.LgCommandSetByUser || reported < 0) return;
            if (reported > 0) cfg.LgCommand = false;
            else if (cfg.LgCommand == null) cfg.LgCommand = true;
        }

        /// <summary>
        /// Switches a monitor's input with the standard DDC/CI command, plus LG's own command through
        /// the NVIDIA driver when <paramref name="lgCommand"/> is set (see <see cref="NeedsLgCommand"/>).
        /// </summary>
        public static bool SetInput(MonitorInfo m, int code, bool lgCommand)
        {
            bool ok;
            lock (Io)
            {
                if (m.Disposed) return false;
                ok = Native.SetVCPFeature(m.Handle, 0x60, (uint)code);
            }
            if (lgCommand)
            {
                System.Threading.Thread.Sleep(60); // DDC/CI wants a short gap between commands
                ok |= NvDdc.SetLgInput(m.Device, code);
            }
            return ok;
        }

        /// <summary>True while Windows still lists the display (e.g. \.\DISPLAY1) as connected.</summary>
        public static bool IsConnected(string device)
        {
            bool found = false;
            Native.MonitorEnumProc proc = (h, dc, r, d) =>
            {
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
                if (Native.GetMonitorInfo(h, ref mi) && string.Equals(mi.szDevice, device, StringComparison.OrdinalIgnoreCase)) found = true;
                return true;
            };
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
            GC.KeepAlive(proc);
            return found;
        }

        /// <summary>The input this PC is on: what the monitor reports if it's believable, else how it's cabled.</summary>
        public static int ThisPcInput(MonitorInfo m, int reported, List<int> supported)
        {
            bool believable = reported > 0 && (supported.Count == 0 || supported.Contains(reported));
            return believable ? reported : m.CableInput;
        }

        public static int GetInput(MonitorInfo m)
        {
            lock (Io)
            {
                if (m.Disposed) return -1;
                return ReadVcp(m.Handle, 0x60, out uint cur, out _) ? (int)(cur & 0xFF) : -1;
            }
        }

        /// <summary>Inputs the monitor says it has, from its capabilities string. Takes a second or two.</summary>
        public static List<int> GetSupportedInputs(MonitorInfo m)
        {
            var list = new List<int>();
            lock (Io)
            {
                if (m.Disposed) return list;
                try
                {
                    if (!Native.GetCapabilitiesStringLength(m.Handle, out uint len) || len == 0) return list;
                    var buf = new byte[len];
                    if (!Native.CapabilitiesRequestAndCapabilitiesReply(m.Handle, buf, len)) return list;
                    string caps = Encoding.ASCII.GetString(buf).TrimEnd('\0');
                    var match = Regex.Match(caps, @"(?<![0-9A-Fa-f])60\s*\(\s*([0-9A-Fa-f\s]+)\)");
                    if (match.Success)
                    {
                        foreach (var tok in match.Groups[1].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (int.TryParse(tok, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code) && code > 0 && !list.Contains(code))
                                list.Add(code);
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        public static void ReleaseAll()
        {
            lock (Io) ReleaseLocked();
        }

        static void ReleaseLocked()
        {
            foreach (var m in current)
            {
                m.Disposed = true;
                if (m.Handle != IntPtr.Zero) Native.DestroyPhysicalMonitor(m.Handle);
                m.Handle = IntPtr.Zero;
            }
            current = new List<MonitorInfo>();
        }

        static Dictionary<string, List<TargetName>> TargetNames()
        {
            var map = new Dictionary<string, List<TargetName>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                const uint QDC_ONLY_ACTIVE_PATHS = 2;
                if (Native.GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint np, out uint nm) != 0) return map;
                var paths = new Native.DC_PATH_INFO[np];
                var modes = new Native.DC_MODE_INFO[nm];
                if (Native.QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return map;

                for (int i = 0; i < np; i++)
                {
                    var p = paths[i];

                    var src = new Native.DC_SOURCE_NAME();
                    src.header.type = 1; // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
                    src.header.size = (uint)Marshal.SizeOf<Native.DC_SOURCE_NAME>();
                    src.header.adapterId = p.sourceInfo.adapterId;
                    src.header.id = p.sourceInfo.id;
                    if (Native.DisplayConfigGetDeviceInfo(ref src) != 0) continue;

                    var tgt = new Native.DC_TARGET_NAME();
                    tgt.header.type = 2; // DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME
                    tgt.header.size = (uint)Marshal.SizeOf<Native.DC_TARGET_NAME>();
                    tgt.header.adapterId = p.targetInfo.adapterId;
                    tgt.header.id = p.targetInfo.id;
                    if (Native.DisplayConfigGetDeviceInfo(ref tgt) != 0) continue;

                    string gdi = src.viewGdiDeviceName ?? "";
                    if (!map.TryGetValue(gdi, out var list)) map[gdi] = list = new List<TargetName>();
                    list.Add(new TargetName { Friendly = tgt.monitorFriendlyDeviceName, Path = tgt.monitorDevicePath, Technology = p.targetInfo.outputTechnology });
                }
            }
            catch (Exception ex)
            {
                App.Log("Display names unavailable: " + ex.Message);
            }
            return map;
        }
    }
}
