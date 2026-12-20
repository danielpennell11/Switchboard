using Switchboard;
using Xunit;

namespace Switchboard.Tests;

/// <summary>The rules behind Breaks & Bedtime, run over simulated days in 15-second ticks.</summary>
public class ReminderTests
{
    static readonly DateTime Day = new(2026, 12, 4);
    static readonly AppSettings Defaults = new();   // walk 60 min, grass 8 h, bedtime 11:30 PM, morning 5 AM
    static TimeSpan Active(DateTime t) => TimeSpan.FromSeconds(5);

    /// <summary>Simulates <paramref name="minutes"/> of use; returns every reminder that would have shown.</summary>
    static List<(DateTime At, Reminder What)> Run(ActivityState st, AppSettings s, DateTime from, int minutes, Func<DateTime, TimeSpan> idleAt)
    {
        var shown = new List<(DateTime, Reminder)>();
        for (var t = from; t < from.AddMinutes(minutes); t = t.AddSeconds(15))
        {
            var idle = idleAt(t);
            WellbeingRules.Tick(st, s, t, idle);
            var due = WellbeingRules.Due(st, s, t, idle);
            if (due != Reminder.None) { WellbeingRules.Shown(st, due, t); shown.Add((t, due)); }
        }
        return shown;
    }

    [Fact]
    public void Walk_after_an_hour_then_every_half_hour()
    {
        var r = Run(new ActivityState(), Defaults, Day.AddHours(10), 125, Active);
        Assert.Equal(new[] { Day.AddHours(11), Day.AddHours(11.5), Day.AddHours(12) }, r.Select(x => x.At));
        Assert.All(r, x => Assert.Equal(Reminder.Walk, x.What));
    }

    [Fact]
    public void Regular_breaks_mean_no_walk_reminder()
    {
        var start = Day.AddHours(10);
        var r = Run(new ActivityState(), Defaults, start, 180, t =>
        {
            double m = (t - start).TotalMinutes % 55;
            return m >= 50 ? TimeSpan.FromMinutes(m - 49) : TimeSpan.FromSeconds(5);
        });
        Assert.DoesNotContain(r, x => x.What == Reminder.Walk);
    }

    [Fact]
    public void Time_away_counts_for_nothing()
    {
        var st = new ActivityState();
        var r = Run(st, Defaults, Day.AddHours(10), 240, t => TimeSpan.FromMinutes(30));
        Assert.Equal(0, st.TodaySeconds);
        Assert.Empty(r);
    }

    [Fact]
    public void Touch_grass_at_eight_hours_and_at_most_hourly()
    {
        var start = Day.AddHours(8);
        var r = Run(new ActivityState(), Defaults, start, 10 * 60,
            t => (t - start).TotalMinutes % 50 >= 44 ? TimeSpan.FromMinutes(6) : TimeSpan.FromSeconds(5));
        var grass = r.Where(x => x.What == Reminder.Grass).ToList();
        Assert.NotEmpty(grass);
        double hours = (grass[0].At - start).TotalHours;
        Assert.InRange(hours, 8, 10);
        Assert.All(grass.Zip(grass.Skip(1)), p => Assert.True((p.Second.At - p.First.At).TotalMinutes >= 60));
    }

    [Fact]
    public void Never_two_reminders_within_half_an_hour()
    {
        var r = Run(new ActivityState(), Defaults, Day.AddHours(9), 15 * 60 + 30, Active);
        Assert.All(r.Zip(r.Skip(1)), p => Assert.True((p.Second.At - p.First.At).TotalMinutes >= 30));
    }

    [Fact]
    public void Bedtime_from_half_eleven_until_morning()
    {
        var r = Run(new ActivityState(), Defaults, Day.AddHours(23), 90, Active);
        Assert.Equal(Day.AddHours(23.5), r.First(x => x.What == Reminder.Bedtime).At);
        Assert.DoesNotContain(Run(new ActivityState(), Defaults, Day.AddDays(1).AddHours(5), 60, Active), x => x.What == Reminder.Bedtime);
        Assert.DoesNotContain(Run(new ActivityState(), Defaults, Day.AddHours(20), 120, Active), x => x.What == Reminder.Bedtime);
    }

    [Fact]
    public void Bedtime_after_midnight()
    {
        var r = Run(new ActivityState(), new AppSettings { BedtimeMinutes = 30 }, Day.AddHours(23.5), 90, Active);
        Assert.Equal(Day.AddDays(1).AddMinutes(30), r.First(x => x.What == Reminder.Bedtime).At);
    }

    [Fact]
    public void Day_starts_at_the_morning_time()
    {
        var st = new ActivityState();
        Run(st, Defaults, Day.AddHours(23), 120, Active);   // 11 PM – 1 AM
        Assert.Equal(Day, st.Day);
        Assert.True(st.TodaySeconds > 100 * 60);
        Run(st, Defaults, Day.AddDays(1).AddHours(5).AddMinutes(1), 1, Active);
        Assert.Equal(Day.AddDays(1), st.Day);
        Assert.True(st.TodaySeconds < 120);
    }

    [Fact]
    public void Sleeping_PC_adds_no_time_and_counts_as_a_break()
    {
        var st = new ActivityState();
        Run(st, Defaults, Day.AddHours(10), 50, Active);
        double before = st.TodaySeconds;
        WellbeingRules.Tick(st, Defaults, Day.AddHours(14), TimeSpan.FromSeconds(5));
        Assert.True(st.TodaySeconds - before <= 60);
        Assert.Equal(0, st.StretchSeconds);
    }

    [Fact]
    public void Off_switches_stop_reminders()
    {
        Assert.Empty(Run(new ActivityState(), new AppSettings { RemindersEnabled = false }, Day.AddHours(22), 180, Active));
        Assert.Empty(Run(new ActivityState(), new AppSettings { WalkAfterMinutes = 0, GrassAfterHours = 0, BedtimeEnabled = false }, Day.AddHours(22), 180, Active));
    }

    [Theory]
    [InlineData(40, true, false, true, true)]     // watching a video = at the PC
    [InlineData(240, true, false, true, false)]   // video left running 4 h = away
    [InlineData(10, false, false, true, false)]   // idle 10 min = away
    [InlineData(0, false, true, true, false)]     // locked = away
    [InlineData(0, true, false, false, false)]    // displays off = away
    public void Watching_counts_but_locked_or_dark_never_does(double idleMinutes, bool watching, bool locked, bool displaysOn, bool present)
    {
        var away = WellbeingRules.Away(TimeSpan.FromMinutes(idleMinutes), watching, locked, displaysOn, TimeSpan.FromHours(5));
        Assert.Equal(present, away < WellbeingRules.ActiveIdle);
    }

    [Fact]
    public void Displays_waking_by_themselves_arent_a_person()
    {
        // Displays turned off an hour ago, an app keeping them on woke them 1 minute ago, nobody has touched anything.
        var away = WellbeingRules.Away(TimeSpan.FromMinutes(60), watching: true, locked: false, displaysOn: true, displaysOnFor: TimeSpan.FromMinutes(1));
        Assert.True(away >= WellbeingRules.ActiveIdle);
        // ...so no bedtime card at 12:48 AM.
        var st = new ActivityState();
        WellbeingRules.Tick(st, Defaults, Day.AddHours(24.8), away);
        Assert.Equal(Reminder.None, WellbeingRules.Due(st, Defaults, Day.AddHours(24.8), away));
        // Once they move the mouse, watching counts again.
        var back = WellbeingRules.Away(TimeSpan.FromSeconds(30), watching: true, locked: false, displaysOn: true, displaysOnFor: TimeSpan.FromMinutes(1));
        Assert.Equal(TimeSpan.Zero, back);
    }

    [Theory]
    [InlineData(0.2, 0.2, false)]     // the watch saw the same input Windows did
    [InlineData(0.1, 900.0, true)]      // a key pressed with an admin app in front: Windows saw it, the watch didn't
    [InlineData(0.1, null, true)]     // the watch has seen nothing at all (dropped by Windows)
    [InlineData(600, 600.3, false)]   // nobody has touched anything
    public void Input_the_watch_missed_counts_as_a_person(double windowsIdle, double? watchIdle, bool missed)
    {
        Assert.Equal(missed, DisplayPower.MissedInput(TimeSpan.FromSeconds(windowsIdle), watchIdle is double w ? TimeSpan.FromSeconds(w) : null));
        if (missed) Assert.False(DisplayPower.IsNudge(realInput: false, travelPixels: 0, missedInput: true));
    }

    [Theory]
    [InlineData(false, 4, true)]      // a phone buzzing on the desk shifts the mouse a few pixels
    [InlineData(false, 59, true)]
    [InlineData(false, 300, false)]   // someone moving the mouse to wake the PC
    [InlineData(true, 0, false)]      // a click, key or scroll is always a person
    public void Mouse_nudges_dont_count_as_waking_up(bool realInput, double travel, bool nudge) =>
        Assert.Equal(nudge, DisplayPower.IsNudge(realInput, travel));

    [Theory]
    [InlineData(600, 600.2, true)]    // no input since they went off 10 minutes ago
    [InlineData(0.1, 600, false)]     // a key or mouse move just woke them
    [InlineData(30, 600, false)]      // touched 30 s ago while off (a mouse bump), then woke
    public void Stray_wakes_are_input_free(double idleSeconds, double offSeconds, bool stray) =>
        Assert.Equal(stray, DisplayPower.WokeByItself(TimeSpan.FromSeconds(idleSeconds), TimeSpan.FromSeconds(offSeconds)));

    [Fact]
    public void Moods_follow_the_day_without_numbers()
    {
        var st = new ActivityState();
        Run(st, Defaults, Day.AddHours(10), 30, Active);
        var happy = WellbeingRules.Mood(st, Defaults, Day.AddHours(10.5));
        Run(st, Defaults, Day.AddHours(10.5), 40, Active);
        var walk = WellbeingRules.Mood(st, Defaults, Day.AddHours(11.2));
        var bed = WellbeingRules.Mood(st, Defaults, Day.AddHours(23.75));
        Assert.Equal(ShibaPose.Awake, happy.Pose);
        Assert.Equal(ShibaPose.Walking, walk.Pose);
        Assert.Equal(ShibaPose.Sleepy, bed.Pose);
        Assert.DoesNotContain(happy.Line + walk.Line + bed.Line, char.IsDigit);
    }

    // ---------- snooze ----------

    /// <summary>Like Run, but snoozes the first card of kind <paramref name="snooze"/> for <paramref name="minutes"/>.</summary>
    static List<(DateTime At, Reminder What)> RunSnoozing(ActivityState st, AppSettings s, DateTime from, int length, Reminder snooze, int minutes, Func<DateTime, TimeSpan> idleAt = null)
    {
        idleAt ??= Active;
        bool snoozed = false;
        var shown = new List<(DateTime, Reminder)>();
        for (var t = from; t < from.AddMinutes(length); t = t.AddSeconds(15))
        {
            var idle = idleAt(t);
            WellbeingRules.Tick(st, s, t, idle);
            var due = WellbeingRules.Due(st, s, t, idle);
            if (due == Reminder.None) continue;
            WellbeingRules.Shown(st, due, t);
            shown.Add((t, due));
            if (due == snooze && !snoozed) { WellbeingRules.Snooze(st, s, due, minutes, t); snoozed = true; }
        }
        return shown;
    }

    [Fact]
    public void Snoozed_walk_comes_back_when_the_snooze_ends_not_before()
    {
        // Walk at 11:00, snoozed 10 minutes: back at 11:10, sooner than the usual 30-minute gap.
        var r = RunSnoozing(new ActivityState(), Defaults, Day.AddHours(10), 75, Reminder.Walk, 10);
        Assert.Equal(new[] { Day.AddHours(11), Day.AddHours(11).AddMinutes(10) }, r.Select(x => x.At));
    }

    [Fact]
    public void Long_walk_snooze_holds_back_the_usual_repeats()
    {
        // Snoozed 2 hours at 11:00: no 11:30, 12:00 or 12:30 nudges; back at 1:00.
        var r = RunSnoozing(new ActivityState(), Defaults, Day.AddHours(10), 185, Reminder.Walk, 120);
        Assert.Equal(new[] { Day.AddHours(11), Day.AddHours(13) }, r.Where(x => x.What == Reminder.Walk).Select(x => x.At));
    }

    [Fact]
    public void Taking_the_walk_ends_the_snooze()
    {
        // Snoozed 30 minutes at 11:00, then a 10-minute break at 11:10: nothing at 11:30.
        var start = Day.AddHours(10);
        var r = RunSnoozing(new ActivityState(), Defaults, start, 100, Reminder.Walk, 30,
            t => t >= Day.AddHours(11).AddMinutes(10) && t < Day.AddHours(11).AddMinutes(20) ? TimeSpan.FromMinutes(6) : TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { Day.AddHours(11) }, r.Select(x => x.At));
    }

    [Fact]
    public void Snoozed_bedtime_comes_back_after_the_snooze()
    {
        // Bedtime at 11:30 PM, snoozed 15 minutes: back at 11:45 PM.
        var r = RunSnoozing(new ActivityState(), Defaults, Day.AddHours(23), 50, Reminder.Bedtime, 15);
        Assert.Equal(new[] { Day.AddHours(23.5), Day.AddHours(23.75) }, r.Where(x => x.What == Reminder.Bedtime).Select(x => x.At));
    }

    [Fact]
    public void Rest_of_tonight_quiets_bedtime_until_morning()
    {
        var st = new ActivityState();
        var r = RunSnoozing(st, Defaults, Day.AddHours(23), 6 * 60, Reminder.Bedtime, WellbeingRules.RestOfTonight,
            t => (t - Day.AddHours(23)).TotalMinutes % 50 >= 44 ? TimeSpan.FromMinutes(6) : TimeSpan.FromSeconds(5));   // breaks, so walks stay out of it
        Assert.Equal(new[] { Day.AddHours(23.5) }, r.Where(x => x.What == Reminder.Bedtime).Select(x => x.At));
        // ...and the next night it's back.
        var next = Run(st, Defaults, Day.AddDays(1).AddHours(23), 45, Active);
        Assert.Contains(next, x => x.What == Reminder.Bedtime);
    }

    [Fact]
    public void Snooze_menus_offer_a_range_of_times()
    {
        Assert.True(WellbeingRules.WalkSnoozes.Length >= 4);
        Assert.Contains(WellbeingRules.BedtimeSnoozes, x => x.Minutes == WellbeingRules.RestOfTonight);
        Assert.All(WellbeingRules.WalkSnoozes, x => Assert.True(x.Minutes > 0));
    }
}
