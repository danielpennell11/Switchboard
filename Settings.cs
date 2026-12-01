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

    public sealed class MonitorConfig
    {
        /// <summary>Stable Windows device path of the monitor.</summary>
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>DDC/CI input code (VCP 0x60) the other PC is plugged into. 0 = not set.</summary>
        public int OtherInput { get; set; }
        /// <summary>The monitor stops listening to this PC once it switches away, so only its
        /// own buttons (or the other PC) can switch it back. Found by Test.</summary>
        public bool OneWay { get; set; }
    }

    public sealed class AppSettings
    {
        public bool FirstRun { get; set; } = true;
        public bool LaunchAtLogin { get; set; } = true;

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
        public string OtherPcName { get; set; } = "Second PC";
        public List<MonitorConfig> Monitors { get; set; } = new List<MonitorConfig>();

        // Keep Awake
        /// <summary>0 = indefinitely, otherwise minutes.</summary>
        public int KeepAwakeDefaultMinutes { get; set; } = 0;
        public bool KeepDisplaysOn { get; set; } = true;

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
        public bool HasInputSwitch => InputSwitchEnabled && Monitors.Any(m => m.OtherInput > 0);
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
                        s.Monitors ??= new List<MonitorConfig>();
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
            return new AppSettings();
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
