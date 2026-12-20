using System.Collections.Generic;

namespace Switchboard
{
    /// <summary>
    /// Short notes shown once after an update (a notification that opens Settings › About, where they're listed).
    /// Add an entry for each release whose changes people should notice.
    /// </summary>
    internal static class WhatsNew
    {
        static readonly Dictionary<string, string[]> Notes = new()
        {
            ["0.8.5"] = new[]
            {
                "Waking the displays always works, even with an app running as administrator in front: if Windows saw your keyboard or mouse, they stay on.",
            },
            ["0.8.4"] = new[]
            {
                "Displays you turn off stay off when the mouse gets nudged (a phone buzzing on the desk, a bumped desk), not just in the first two seconds. A click or key press still wakes them.",
            },
            ["0.8.3"] = new[]
            {
                "Displays you turn off with Switchboard stay off until you touch the keyboard or mouse; if an app or Windows wakes them, Switchboard turns them off again.",
                "Reminders no longer pop up when the displays wake up by themselves in the night.",
            },
            ["0.8.2"] = new[]
            {
                "The walk and bedtime reminders have a Snooze button: pick 10 minutes up to 2 hours, or \"Rest of tonight\" for bedtime.",
            },
            ["0.8.1"] = new[]
            {
                "If your graphics driver resets, Switchboard now restarts itself instead of showing blank grey windows.",
            },
            ["0.8.0"] = new[]
            {
                "Notes like these after each update, also listed in Settings › About.",
                "You can turn off automatic updates in Settings › About and update when it suits you.",
                "Settings › Advanced › Copy diagnostics makes a report to send with a problem.",
                "A much smaller download: Switchboard now uses Microsoft's .NET 10 runtime.",
            },
        };

        public static string Version => typeof(WhatsNew).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        /// <summary>Notes for the running version, if there are any.</summary>
        public static string[] Current => Notes.GetValueOrDefault(Version);

        /// <summary>Notes for <paramref name="version"/>, if there are any (for tests).</summary>
        public static string[] For(string version) => Notes.GetValueOrDefault(version);

        /// <summary>
        /// True once per version, after an update. A fresh install doesn't count; settings from before
        /// this feature existed have no version recorded, which counts as an update. Records the version.
        /// </summary>
        public static bool ShouldShow(AppSettings s) => ShouldShow(s, Version, Current != null);

        internal static bool ShouldShow(AppSettings s, string version, bool hasNotes)
        {
            bool updated = s.LastVersion != version && (s.LastVersion != null || !s.FirstRun);
            s.LastVersion = version;
            return updated && hasNotes;
        }
    }
}
