using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Switchboard
{
    /// <summary>
    /// A plain-text report for troubleshooting (Settings › Advanced › Copy diagnostics): versions, every
    /// display as Switchboard sees it over DDC/CI, the other PCs, settings and the recent log.
    /// It includes monitor and PC names, so the user decides where to send it.
    /// </summary>
    internal static class Diagnostics
    {
        const int LogLines = 300;

        public static async Task<string> BuildAsync(App app)
        {
            var s = app.Settings;
            var u = app.Updates;
            var sb = new StringBuilder();
            sb.AppendLine($"Switchboard {WhatsNew.Version} diagnostics, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Install: {(Updater.IsInstalledCopy ? "Setup" : "developer/portable copy")} ({Environment.ProcessPath}), updates "
                          + (u == null || !u.Enabled ? "off" : s.AutoUpdate ? "automatic" : "manual")
                          + (u?.Ready != null ? $", {u.Ready.Version} downloaded" : "")
                          + (u?.Available != null ? $", {u.Available} available" : ""));
            sb.AppendLine($"Windows: {WindowsVersion()}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}");
            sb.AppendLine($".NET: {Environment.Version}");
            sb.AppendLine($"NVIDIA DDC (for LG's input command): {(NvDdc.Available ? "available" : "not available")}");
            if (app.Power != null && app.Awake != null)
                sb.AppendLine($"State: displays {(app.Power.DisplaysOn ? "on" : "off")}, Keep Awake {(app.Awake.IsOn ? app.Awake.Status : "off")}");
            sb.AppendLine();

            sb.AppendLine("Other PCs: " + (s.OtherPcs.Count == 0 ? "(none)" : string.Join(", ", s.OtherPcs.Select(p => $"{p.Name} [{p.Id}]")))
                          + (s.InputSwitchEnabled ? "" : " (switching is off)"));
            sb.AppendLine();

            sb.AppendLine("Displays (read now over DDC/CI):");
            try
            {
                var lines = await Task.Run(() => Monitors.Refresh().Select(m =>
                {
                    var cfg = s.Monitors.FirstOrDefault(c => string.Equals(c.Key, m.Key, StringComparison.OrdinalIgnoreCase));
                    var line = new StringBuilder();
                    line.AppendLine($"  {m.Name} on {m.Device}: DDC/CI {(m.Ddc ? "yes" : "no")}, cable {(m.CableInput > 0 ? Monitors.InputName(m.CableInput) : "unknown")}, LG {(m.IsLg ? "yes" : "no")}");
                    line.AppendLine($"    key {m.Key}");
                    if (m.Ddc)
                    {
                        int now = Monitors.GetInput(m);
                        var supported = Monitors.GetSupportedInputs(m);
                        line.AppendLine($"    input reported {Code(m.ReportedInput)} at start, {Code(now)} now; brightness {m.Brightness}/{m.MaxBrightness}");
                        line.AppendLine($"    lists inputs: {(supported.Count == 0 ? "(none)" : string.Join(", ", supported.Select(c => $"{Monitors.InputName(c)} ({Code(c)})")))}");
                    }
                    if (cfg != null)
                    {
                        string inputs = cfg.Inputs.Count == 0 ? "(none)" : string.Join(", ", cfg.Inputs.Select(kv =>
                            $"{s.OtherPcs.FirstOrDefault(p => p.Id == kv.Key)?.Name ?? kv.Key} → {Monitors.InputName(kv.Value)}"));
                        line.AppendLine($"    switch {(cfg.Switch ? "on" : "off")}, inputs {inputs}, one-way {(cfg.OneWay ? "yes" : "no")}, "
                                        + $"LG command {(cfg.LgCommand is bool b ? (b ? "on" : "off") : "not learned")}{(cfg.LgCommandSetByUser ? " (chosen)" : "")}, "
                                        + $"sends it now {(Monitors.NeedsLgCommand(m, cfg) ? "yes" : "no")}");
                    }
                    return line.ToString();
                }).ToList());
                if (lines.Count == 0) sb.AppendLine("  (none found)");
                foreach (var l in lines) sb.Append(l);
            }
            catch (Exception ex) { sb.AppendLine("  couldn't read: " + ex.Message); }
            sb.AppendLine();

            sb.AppendLine("Settings:");
            sb.AppendLine(JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
            sb.AppendLine();

            var log = ReadLog();
            sb.AppendLine($"Log (last {Math.Min(LogLines, log.Length)} of {log.Length} lines):");
            foreach (var line in log.Skip(Math.Max(0, log.Length - LogLines))) sb.AppendLine(line);
            return sb.ToString();
        }

        static string Code(int c) => c < 0 ? "no answer" : "0x" + c.ToString("X2");

        static string[] ReadLog()
        {
            try
            {
                string path = Path.Combine(SettingsStore.Folder, "log.txt");
                if (!File.Exists(path)) return Array.Empty<string>();
                using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var r = new StreamReader(f);
                return r.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).Where(l => l.Length > 0).ToArray();
            }
            catch (Exception ex) { return new[] { "(couldn't read the log: " + ex.Message + ")" }; }
        }

        static string WindowsVersion()
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                string name = k?.GetValue("ProductName") as string ?? "Windows";
                if (Environment.OSVersion.Version.Build >= 22000) name = name.Replace("Windows 10", "Windows 11");
                return $"{name} {k?.GetValue("DisplayVersion")} (build {k?.GetValue("CurrentBuild")}.{k?.GetValue("UBR")})";
            }
            catch { return Environment.OSVersion.VersionString; }
        }
    }
}
