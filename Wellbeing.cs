using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Switchboard
{
    internal enum Reminder { None, Walk, Grass, Bedtime }

    /// <summary>What the reminders need to remember. Saved to activity.json so a restart doesn't reset the day.</summary>
    public sealed class ActivityState
    {
        /// <summary>The day being counted. A day starts at the morning time, so late nights count toward the day before.</summary>
        public DateTime Day { get; set; }
        /// <summary>Active seconds at the PC so far today.</summary>
        public double TodaySeconds { get; set; }
        /// <summary>Active seconds since the last break (5+ minutes away).</summary>
        public double StretchSeconds { get; set; }
        public DateTime LastTick { get; set; }
        public DateTime? LastReminderAt { get; set; }
        /// <summary>The stretch length when the last walk reminder showed; -1 = none this stretch.</summary>
        public double WalkShownAtStretch { get; set; } = -1;
        public DateTime? GrassShownAt { get; set; }
        public DateTime? BedtimeShownAt { get; set; }
        /// <summary>Snoozed from the walk card: no walk reminder before this, then one right away if still due.</summary>
        public DateTime? WalkSnoozedUntil { get; set; }
        /// <summary>Snoozed from the bedtime card: no bedtime reminder before this, then one right away if still late.</summary>
        public DateTime? BedtimeSnoozedUntil { get; set; }
    }

    /// <summary>
    /// The rules behind the gentle reminders, kept free of clocks and windows so they can be tested.
    /// Only active time counts (keyboard or mouse used within the last 2 minutes); 5 minutes away is a break.
    /// No app names, window titles or screenshots are ever recorded.
    /// </summary>
    internal static class WellbeingRules
    {
        public static readonly TimeSpan ActiveIdle = TimeSpan.FromMinutes(2);   // idle less than this = at the PC
        public static readonly TimeSpan BreakIdle = TimeSpan.FromMinutes(5);    // idle this long = a break
        public static readonly TimeSpan MinGap = TimeSpan.FromMinutes(30);      // never two reminders closer than this
        public static readonly TimeSpan WalkRepeat = TimeSpan.FromMinutes(30);  // more walk nudges while the stretch goes on
        public static readonly TimeSpan GrassRepeat = TimeSpan.FromMinutes(60);
        public static readonly TimeSpan BedtimeRepeat = TimeSpan.FromMinutes(30);
        static readonly TimeSpan MaxTick = TimeSpan.FromSeconds(60);            // sleep/hibernate gaps don't count
        public static readonly TimeSpan WatchingCap = TimeSpan.FromHours(3);    // a video left playing longer than this = nobody's there

        /// <summary>Snooze choices on the walk card, in minutes.</summary>
        public static readonly (string Label, int Minutes)[] WalkSnoozes =
        {
            ("10 minutes", 10), ("15 minutes", 15), ("30 minutes", 30), ("45 minutes", 45), ("1 hour", 60), ("2 hours", 120),
        };

        /// <summary>Snooze choices on the bedtime card, in minutes. <see cref="RestOfTonight"/> stops bedtime reminders until morning.</summary>
        public const int RestOfTonight = -1;
        public static readonly (string Label, int Minutes)[] BedtimeSnoozes =
        {
            ("10 minutes", 10), ("15 minutes", 15), ("30 minutes", 30), ("45 minutes", 45), ("1 hour", 60), ("Rest of tonight", RestOfTonight),
        };

        /// <summary>
        /// How long the person has really been away. Watching a video (an app keeping the displays on)
        /// counts as being at the PC even without touching the mouse; a locked PC or dark displays never do.
        /// Watching only counts once someone has touched the keyboard or mouse since the displays last came on
        /// (<paramref name="displaysOnFor"/>): displays that woke up on their own in the night aren't a person.
        /// </summary>
        public static TimeSpan Away(TimeSpan inputIdle, bool watching, bool locked, bool displaysOn, TimeSpan displaysOnFor)
        {
            if (locked || !displaysOn) return TimeSpan.MaxValue;
            if (watching && inputIdle < WatchingCap && inputIdle < displaysOnFor) return TimeSpan.Zero;
            return inputIdle;
        }

        /// <summary>The counting day for <paramref name="now"/>: it rolls over at the morning time, not midnight.</summary>
        public static DateTime DayOf(DateTime now, int morningMinutes) => now.AddMinutes(-morningMinutes).Date;

        public static bool InBedtime(DateTime now, AppSettings s)
        {
            if (!s.BedtimeEnabled) return false;
            int t = now.Hour * 60 + now.Minute, bed = s.BedtimeMinutes, morning = s.MorningMinutes;
            return bed > morning ? (t >= bed || t < morning) : (t >= bed && t < morning);
        }

        /// <summary>Adds the time since the last tick, if the person was at the PC.</summary>
        public static void Tick(ActivityState st, AppSettings s, DateTime now, TimeSpan idle)
        {
            var day = DayOf(now, s.MorningMinutes);
            if (st.Day != day)
            {
                st.Day = day;
                st.TodaySeconds = 0;
                st.StretchSeconds = 0;
                st.WalkShownAtStretch = -1;
                st.GrassShownAt = null;
                st.BedtimeShownAt = null;
                st.WalkSnoozedUntil = null;
                st.BedtimeSnoozedUntil = null;
            }

            var dt = st.LastTick == default ? TimeSpan.Zero : now - st.LastTick;
            if (dt < TimeSpan.Zero) dt = TimeSpan.Zero;
            bool gap = dt >= BreakIdle;                 // PC was asleep, off, or Switchboard wasn't running
            if (dt > MaxTick) dt = MaxTick;
            st.LastTick = now;

            if (idle >= BreakIdle || gap)
            {
                st.StretchSeconds = 0;          // stepped away: the stretch starts over
                st.WalkShownAtStretch = -1;
                st.WalkSnoozedUntil = null;     // and that was the walk, so the snooze is done
            }
            else if (idle < ActiveIdle)
            {
                st.TodaySeconds += dt.TotalSeconds;
                st.StretchSeconds += dt.TotalSeconds;
            }
        }

        /// <summary>The reminder that's due now, if any. Bedtime first, then touch grass, then a walk.</summary>
        public static Reminder Due(ActivityState st, AppSettings s, DateTime now, TimeSpan idle)
        {
            if (!s.RemindersEnabled || idle >= ActiveIdle) return Reminder.None;   // only nudge someone who's there

            bool inBedtime = InBedtime(now, s);
            bool walkDue = s.WalkAfterMinutes > 0 && st.StretchSeconds >= s.WalkAfterMinutes * 60.0;
            bool bedSnoozed = st.BedtimeSnoozedUntil is DateTime bedUntil && now < bedUntil;
            bool walkSnoozed = st.WalkSnoozedUntil is DateTime walkUntil && now < walkUntil;

            // A snooze that has run out comes back right away, whatever the usual gaps say.
            if (st.BedtimeSnoozedUntil != null && !bedSnoozed && inBedtime) return Reminder.Bedtime;
            if (st.WalkSnoozedUntil != null && !walkSnoozed && walkDue) return Reminder.Walk;

            if (st.LastReminderAt is DateTime last && now - last < MinGap) return Reminder.None;

            if (inBedtime && !bedSnoozed && (st.BedtimeShownAt is not DateTime bed || now - bed >= BedtimeRepeat))
                return Reminder.Bedtime;
            if (s.GrassAfterHours > 0 && st.TodaySeconds >= s.GrassAfterHours * 3600.0
                && (st.GrassShownAt is not DateTime grass || now - grass >= GrassRepeat))
                return Reminder.Grass;
            if (walkDue && !walkSnoozed
                && (st.WalkShownAtStretch < 0 || st.StretchSeconds - st.WalkShownAtStretch >= WalkRepeat.TotalSeconds))
                return Reminder.Walk;
            return Reminder.None;
        }

        public static void Shown(ActivityState st, Reminder r, DateTime now)
        {
            st.LastReminderAt = now;
            switch (r)
            {
                case Reminder.Walk: st.WalkShownAtStretch = st.StretchSeconds; st.WalkSnoozedUntil = null; break;
                case Reminder.Grass: st.GrassShownAt = now; break;
                case Reminder.Bedtime: st.BedtimeShownAt = now; st.BedtimeSnoozedUntil = null; break;
            }
        }

        /// <summary>
        /// Holds a walk or bedtime reminder back for <paramref name="minutes"/>; it shows again as soon as that's up,
        /// if it's still due. <see cref="RestOfTonight"/> quiets bedtime until the morning time.
        /// </summary>
        public static void Snooze(ActivityState st, AppSettings s, Reminder r, int minutes, DateTime now)
        {
            DateTime until;
            if (minutes == RestOfTonight)
            {
                until = now.Date.AddMinutes(s.MorningMinutes);
                if (until <= now) until = until.AddDays(1);
            }
            else until = now.AddMinutes(Math.Max(1, minutes));

            if (r == Reminder.Walk) st.WalkSnoozedUntil = until;
            else if (r == Reminder.Bedtime) st.BedtimeSnoozedUntil = until;
        }

        /// <summary>The Shiba's mood for the panel: a pose and a short line, never a number.</summary>
        public static (ShibaPose Pose, string Line) Mood(ActivityState st, AppSettings s, DateTime now)
        {
            if (InBedtime(now, s)) return (ShibaPose.Sleepy, "It's getting late. Bed soon?");
            if (s.GrassAfterHours > 0 && st.TodaySeconds >= s.GrassAfterHours * 3600.0)
                return (ShibaPose.Grass, "Some fresh air would be nice.");
            if (s.WalkAfterMinutes > 0 && st.StretchSeconds >= s.WalkAfterMinutes * 60.0)
                return (ShibaPose.Walking, "Up for a little walk?");
            if (s.WalkAfterMinutes > 0 && st.StretchSeconds >= s.WalkAfterMinutes * 60.0 * 0.75)
                return (ShibaPose.Restless, "Getting a bit restless.");
            return (ShibaPose.Awake, "Happy to see you.");
        }
    }

    /// <summary>Runs the reminders: samples activity every 15 seconds, shows a reminder card when one is due.</summary>
    internal sealed class Wellbeing
    {
        readonly App app;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        readonly ActivityState state;
        DateTime lastSaved = DateTime.Now;
        ShibaPose lastPose;
        string lastLine;
        ReminderCard card;

        /// <summary>Raised when the Shiba's mood changes (for the panel).</summary>
        public event Action MoodChanged;

        static string FilePath => Path.Combine(SettingsStore.Folder, "activity.json");

        public Wellbeing(App app)
        {
            this.app = app;
            state = Load();
            timer.Tick += (s, e) => Tick();
            timer.Start();
            (lastPose, lastLine) = Mood;
        }

        public (ShibaPose Pose, string Line) Mood => WellbeingRules.Mood(state, app.Settings, DateTime.Now);

        void Tick()
        {
            try
            {
                var now = DateTime.Now;
                bool displaysOn = app.Power.DisplaysOn && !app.Power.Settling;   // a nudge that may go back to sleep isn't "on"
                // Our own Keep Awake also keeps the displays on, so it can't tell us someone's watching.
                bool watching = !app.Awake.IsOn && Native.DisplayRequired();
                var idle = WellbeingRules.Away(Native.IdleTime(), watching, Native.IsLocked(), displaysOn, app.Power.OnFor);
                WellbeingRules.Tick(state, app.Settings, now, idle);

                var due = WellbeingRules.Due(state, app.Settings, now, idle);
                if (due != Reminder.None && CanShowNow())
                {
                    WellbeingRules.Shown(state, due, now);
                    Show(due, preview: false);
                }

                var mood = Mood;
                if (mood.Pose != lastPose || mood.Line != lastLine)
                {
                    (lastPose, lastLine) = mood;
                    MoodChanged?.Invoke();
                }

                if (now - lastSaved > TimeSpan.FromMinutes(5)) Save();
            }
            catch (Exception ex) { App.Log("Reminders: " + ex.Message); }
        }

        /// <summary>Never over the goodnight screen, with the displays off, or over an exclusive full-screen game or presentation.</summary>
        bool CanShowNow() =>
            app.Power.DisplaysOn && !app.Power.Settling && !GoodnightOverlay.IsShowing && !Native.FullScreenBusy()
            && (card == null || !card.IsVisible);

        /// <summary>Shows a reminder card. Previews (from Settings) don't count as a real reminder.</summary>
        public void Show(Reminder r, bool preview)
        {
            card?.Close();
            card = r switch
            {
                Reminder.Walk => new ReminderCard(ShibaPose.Walking, "Time for a little walk?",
                    "You've been at the PC a good while. A few minutes away does you both good.",
                    ("Going now", null), ("Later", null),
                    WellbeingRules.WalkSnoozes, m => Snooze(Reminder.Walk, m, preview)),
                Reminder.Grass => new ReminderCard(ShibaPose.Grass, "Go touch some grass?",
                    "It's been a long day at the PC. Some fresh air would be nice.",
                    ("Good idea", null), ("Later", null)),
                _ => new ReminderCard(ShibaPose.Sleepy, "It's getting late",
                    "Time to wind down? Goodnight turns off the displays.",
                    ("Goodnight", () => app.Power.TurnOff()), ("Not yet", null),
                    WellbeingRules.BedtimeSnoozes, m => Snooze(Reminder.Bedtime, m, preview)),
            };
            card.Preview = preview;
            card.ShowCard();
        }

        /// <summary>From a card's Snooze menu. A preview's snooze changes nothing.</summary>
        void Snooze(Reminder r, int minutes, bool preview)
        {
            if (preview) return;
            WellbeingRules.Snooze(state, app.Settings, r, minutes, DateTime.Now);
            App.Log($"Reminders: {r} snoozed until {(r == Reminder.Walk ? state.WalkSnoozedUntil : state.BedtimeSnoozedUntil):HH:mm}.");
            Save();
        }

        public void Save()
        {
            lastSaved = DateTime.Now;
            try
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(state));
            }
            catch (Exception ex) { App.Log("Saving activity: " + ex.Message); }
        }

        static ActivityState Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<ActivityState>(File.ReadAllText(FilePath)) ?? new ActivityState();
            }
            catch (Exception ex) { App.Log("Activity could not be read, starting fresh: " + ex.Message); }
            return new ActivityState();
        }

        public void Stop()
        {
            timer.Stop();
            Save();
            card?.Close();
        }
    }
}
