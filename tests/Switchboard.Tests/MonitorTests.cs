using Switchboard;
using Xunit;

namespace Switchboard.Tests;

/// <summary>When to send LG's own input command (learned per monitor, see Monitors.NeedsLgCommand).</summary>
public class MonitorTests
{
    static MonitorInfo Lg(int reported) => new() { Key = @"\\?\DISPLAY#GSM5B09#x", ReportedInput = reported };

    [Fact]
    public void Monitor_that_reports_its_input_never_gets_the_LG_command()
    {
        // The LG 24UD58: reports DisplayPort correctly, and the LG command upsets it.
        var c = new MonitorConfig();
        Assert.False(Monitors.NeedsLgCommand(Lg(-1), c));
        Monitors.Learn(Lg(15), c, 15);
        Assert.False(Monitors.NeedsLgCommand(Lg(15), c));
        Monitors.Learn(Lg(0), c, 0);            // a glitchy read later
        Assert.False(Monitors.NeedsLgCommand(Lg(0), c));
        Assert.False(Monitors.NeedsLgCommand(Lg(-1), c));
    }

    [Fact]
    public void Monitor_that_reports_zero_gets_the_LG_command_until_it_reports_a_real_input()
    {
        // The LG 27UN500: always says input 0 and only obeys LG's command.
        var c = new MonitorConfig();
        Monitors.Learn(Lg(0), c, 0);
        Assert.True(Monitors.NeedsLgCommand(Lg(0), c));
        Assert.True(Monitors.NeedsLgCommand(Lg(-1), c));
        Monitors.Learn(Lg(17), c, 17);
        Assert.False(Monitors.NeedsLgCommand(Lg(0), c));
    }

    [Fact]
    public void A_choice_made_in_Settings_wins_over_readings()
    {
        var on = new MonitorConfig { LgCommand = true, LgCommandSetByUser = true };
        Monitors.Learn(Lg(15), on, 15);
        Assert.True(Monitors.NeedsLgCommand(Lg(15), on));
        var off = new MonitorConfig { LgCommand = false, LgCommandSetByUser = true };
        Monitors.Learn(Lg(0), off, 0);
        Assert.False(Monitors.NeedsLgCommand(Lg(0), off));
    }

    [Fact]
    public void Other_brands_never_get_the_LG_command()
    {
        var samsung = new MonitorInfo { Key = @"\\?\DISPLAY#SAM71AC#x", ReportedInput = 0 };
        Assert.False(Monitors.NeedsLgCommand(samsung, new MonitorConfig()));
    }

    [Theory]
    [InlineData(0x11, 0x90)]   // HDMI 1
    [InlineData(0x12, 0x91)]   // HDMI 2
    [InlineData(0x0F, 0xD0)]   // DisplayPort 1
    [InlineData(0x10, 0xD1)]   // DisplayPort 2
    [InlineData(0x1B, 0xD1)]   // USB-C
    [InlineData(0x01, 0x00)]   // VGA: no LG code
    public void LG_codes(int standard, int lg) => Assert.Equal(lg, NvDdc.LgCodeFor(standard));
}
