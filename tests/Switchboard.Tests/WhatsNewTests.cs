using Switchboard;
using Xunit;

namespace Switchboard.Tests;

public class WhatsNewTests
{
    [Fact]
    public void Shows_once_after_an_update()
    {
        var s = new AppSettings { FirstRun = false, LastVersion = "0.7.1" };
        Assert.True(WhatsNew.ShouldShow(s, "0.8.0", hasNotes: true));
        Assert.Equal("0.8.0", s.LastVersion);
        Assert.False(WhatsNew.ShouldShow(s, "0.8.0", hasNotes: true));
    }

    [Fact]
    public void Counts_settings_from_before_versions_were_recorded_as_an_update()
    {
        var s = new AppSettings { FirstRun = false };
        Assert.True(WhatsNew.ShouldShow(s, "0.8.0", hasNotes: true));
    }

    [Fact]
    public void Not_on_a_fresh_install_or_without_notes()
    {
        var fresh = new AppSettings();   // FirstRun = true
        Assert.False(WhatsNew.ShouldShow(fresh, "0.8.0", hasNotes: true));
        Assert.Equal("0.8.0", fresh.LastVersion);
        var s = new AppSettings { FirstRun = false, LastVersion = "0.8.0" };
        Assert.False(WhatsNew.ShouldShow(s, "0.8.1", hasNotes: false));
        Assert.Equal("0.8.1", s.LastVersion);
    }

    [Fact]
    public void Notes_for_0_8_0_are_written()
    {
        var notes = WhatsNew.For("0.8.0");
        Assert.NotNull(notes);
        Assert.All(notes, n => Assert.False(string.IsNullOrWhiteSpace(n)));
    }
}
