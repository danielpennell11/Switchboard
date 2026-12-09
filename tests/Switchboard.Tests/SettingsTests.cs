using System.Text.Json;
using Switchboard;
using Xunit;

namespace Switchboard.Tests;

public class SettingsTests
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    [Fact]
    public void Settings_from_before_multiple_PCs_carry_over()
    {
        const string old = """
        {
          "FirstRun": false,
          "OtherPcName": "Lionheart",
          "Monitors": [
            { "Key": "A", "Name": "LG HDR 4K", "OtherInput": 17 },
            { "Key": "B", "Name": "LG Ultra HD", "OtherInput": 17, "OneWay": true }
          ]
        }
        """;
        var s = JsonSerializer.Deserialize<AppSettings>(old, Options);
        s.Upgrade();
        var pc = Assert.Single(s.OtherPcs);
        Assert.Equal("Lionheart", pc.Name);
        Assert.All(s.Monitors, m => Assert.Equal(17, m.InputFor(pc.Id)));
        Assert.True(s.Monitors[1].OneWay);

        string saved = JsonSerializer.Serialize(s, Options);
        Assert.DoesNotContain("\"OtherPcName\"", saved);
        Assert.DoesNotContain("\"OtherInput\"", saved);

        var again = JsonSerializer.Deserialize<AppSettings>(saved, Options);
        again.Upgrade();
        Assert.Equal(pc.Id, Assert.Single(again.OtherPcs).Id);
        Assert.All(again.Monitors, m => Assert.Equal(17, m.InputFor(pc.Id)));
    }

    [Fact]
    public void Fresh_install_has_no_switch_buttons_until_inputs_are_chosen()
    {
        var s = new AppSettings();
        s.Upgrade();
        Assert.Empty(s.SwitchablePcs);
        Assert.Empty(s.Shortcuts);                 // nobody else gets the original user's apps
        Assert.True(s.AutoUpdate);
        Assert.Equal("Win+Alt+End", s.HotkeyDisplaysOff);
    }

    [Fact]
    public void Settings_from_before_this_version_update_automatically()
    {
        var s = JsonSerializer.Deserialize<AppSettings>("""{ "FirstRun": false }""", Options);
        Assert.True(s.AutoUpdate);
        Assert.Null(s.LastVersion);
    }
}
