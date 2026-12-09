using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Switchboard
{
    public sealed class ShortcutItem
    {
        public string Name { get; set; } = "";
        public string Target { get; set; } = "";
        public string Arguments { get; set; } = "";
    }

    /// <summary>Another computer the monitors can be switched to.</summary>
    public sealed class OtherPc
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = "Second PC";
    }

    public sealed class MonitorConfig
    {
        /// <summary>Stable Windows device path of the monitor.</summary>
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>False leaves this monitor alone when switching to any other PC.</summary>
        public bool Switch { get; set; } = true;
        /// <summary>DDC/CI input code (VCP 0x60) each other PC is plugged into, by <see cref="OtherPc.Id"/>. Missing or 0 = not set.</summary>
        public Dictionary<string, int> Inputs { get; set; } = new Dictionary<string, int>();
        /// <summary>Before 0.5 there was one other PC. Read once and moved into <see cref="Inputs"/>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int OtherInput { get; set; }

        public int InputFor(string pcId) => pcId != null && Inputs.TryGetValue(pcId, out int v) ? v : 0;
        public void SetInputFor(string pcId, int code)
        {
            if (code > 0) Inputs[pcId] = code; else Inputs.Remove(pcId);
        }
        /// <summary>The monitor stops listening to this PC once it switches away, so only its
        /// own buttons (or the other PC) can switch it back. Found by Test.</summary>
        public bool OneWay { get; set; }
        /// <summary>
        /// Whether this (LG) monitor also gets LG's own input command. Null = not known yet.
        /// Only monitors that don't report their input need it; on older LG models (24UD58) it
        /// switches the picture without updating the monitor's menu, which then ignores the switch back.
        /// </summary>
        public bool? LgCommand { get; set; }
        /// <summary>The user chose <see cref="LgCommand"/> in Settings; readings never change it then.</summary>
        public bool LgCommandSetByUser { get; set; }
    }

    public sealed class AppSettings
    {
        public bool FirstRun { get; set; } = true;
        public bool LaunchAtLogin { get; set; } = true;

        // Updates
        /// <summary>Off: Switchboard only says once that a new version is out; Update and Restart installs it.</summary>
        public bool AutoUpdate { get; set; } = true;
        /// <summary>The version already announced with automatic updates off, so it's only said once.</summary>
        public string NotifiedUpdate { get; set; }
        /// <summary>The version that last ran, so "What's new" shows once after an update.</summary>
        public string LastVersion { get; set; }

        // Appearance
        public string Theme { get; set; } = "System";   // System, Light, Dark
        public bool UseGlass { get; set; } = true;

        // Hotkeys
        // Win+Alt+End: Ctrl+Alt+End is Ctrl+Alt+Del inside Remote Desktop, and Ctrl+Alt is AltGr on many keyboards.
        public string HotkeyDisplaysOff { get; set; } = "Win+Alt+End";
        public string HotkeyPanel { get; set; } = "Ctrl+Alt+Space";
        public string HotkeyKeepAwake { get; set; } = "";

        // Turn off displays
        public int DisplayOffDelayMs { get; set; } = 500;
        public bool WiggleGuard { get; set; } = true;
        public bool LockOnDisplayOff { get; set; } = false;
        public bool GoodnightEnabled { get; set; } = true;
        public string GoodnightName { get; set; } = "";

        // Monitors
        public bool ShowBrightness { get; set; } = true;
        /// <summary>Off hides the "Switch Displays to …" button and stops reading monitor inputs.</summary>
        public bool InputSwitchEnabled { get; set; } = true;
        /// <summary>Up to <see cref="MaxOtherPcs"/> other computers, each with its own switch button.</summary>
        public List<OtherPc> OtherPcs { get; set; } = new List<OtherPc>();
        public const int MaxOtherPcs = 2;
        /// <summary>Before 0.5 there was one other PC. Read once and moved into <see cref="OtherPcs"/>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string OtherPcName { get; set; }
        public List<MonitorConfig> Monitors { get; set; } = new List<MonitorConfig>();

        // Keep Awake
        /// <summary>0 = indefinitely, otherwise minutes.</summary>
        public int KeepAwakeDefaultMinutes { get; set; } = 0;
        public bool KeepDisplaysOn { get; set; } = true;

        // Breaks & bedtime (gentle reminders; nothing is ever blocked)
        public bool RemindersEnabled { get; set; } = true;
        /// <summary>Walk reminder after this many minutes at the PC without a 5-minute break. 0 = off.</summary>
        public int WalkAfterMinutes { get; set; } = 60;
        /// <summary>Touch-grass reminder once today's time at the PC adds up to this many hours. 0 = off.</summary>
        public int GrassAfterHours { get; set; } = 8;
        public bool BedtimeEnabled { get; set; } = true;
        /// <summary>Minutes after midnight. Bedtime can be after midnight (e.g. 30 = 12:30 AM).</summary>
        public int BedtimeMinutes { get; set; } = 23 * 60 + 30;
        /// <summary>Minutes after midnight when bedtime ends and a new day starts counting.</summary>
        public int MorningMinutes { get; set; } = 5 * 60;
        public bool ShowShibaInPanel { get; set; } = true;

        // Shortcuts
        public List<ShortcutItem> Shortcuts { get; set; } = new List<ShortcutItem>();

        public MonitorConfig MonitorFor(string key, string name)
        {
            var m = Monitors.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            if (m == null)
            {
                m = new MonitorConfig { Key = key, Name = name };
                Monitors.Add(m);
            }
            m.Name = name;
            return m;
        }

        [JsonIgnore]
        public bool HasInputSwitch => SwitchablePcs.Any();

        /// <summary>Other PCs that at least one switched-on monitor has an input set for.</summary>
        [JsonIgnore]
        public IEnumerable<OtherPc> SwitchablePcs => !InputSwitchEnabled ? Enumerable.Empty<OtherPc>()
            : OtherPcs.Where(pc => Monitors.Any(m => m.Switch && m.InputFor(pc.Id) > 0));

        /// <summary>Moves pre-0.5 settings (one other PC) to the list form, and makes sure there's at least one PC.</summary>
        public void Upgrade()
        {
            Monitors ??= new List<MonitorConfig>();
            OtherPcs ??= new List<OtherPc>();
            foreach (var m in Monitors) m.Inputs ??= new Dictionary<string, int>();
            if (OtherPcs.Count == 0)
                OtherPcs.Add(new OtherPc { Name = string.IsNullOrWhiteSpace(OtherPcName) ? "Second PC" : OtherPcName.Trim() });
            var first = OtherPcs[0];
            foreach (var m in Monitors.Where(m => m.OtherInput > 0))
            {
                if (m.InputFor(first.Id) == 0) m.SetInputFor(first.Id, m.OtherInput);
                m.OtherInput = 0;
            }
            OtherPcName = null;
            if (OtherPcs.Count > MaxOtherPcs) OtherPcs.RemoveRange(MaxOtherPcs, OtherPcs.Count - MaxOtherPcs);
        }
    }

    internal static class SettingsStore
    {
        public static string Folder
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Switchboard");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static string FilePath => Path.Combine(Folder, "settings.json");

        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options);
                    if (s != null)
                    {
                        s.Upgrade();
                        s.Shortcuts ??= new List<ShortcutItem>();
                        if (s.HotkeyDisplaysOff == "Ctrl+Alt+End") s.HotkeyDisplaysOff = "Win+Alt+End"; // old default
                        if (s.KeepAwakeDefaultMinutes < 0) s.KeepAwakeDefaultMinutes = 0; // "until renders finish" was removed
                        return s;
                    }
                }
            }
            catch (Exception ex)
            {
                App.Log("Settings could not be read, starting fresh: " + ex.Message);
                try { File.Copy(FilePath, FilePath + ".broken", true); } catch { }
            }
            var fresh = new AppSettings();
            fresh.Upgrade();
            return fresh;
        }

        public static void Save(AppSettings s)
        {
            try
            {
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(s, Options));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex)
            {
                App.Log("Settings could not be saved: " + ex.Message);
            }
        }
    }
}
