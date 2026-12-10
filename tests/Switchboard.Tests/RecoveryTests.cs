using System.Runtime.InteropServices;
using Switchboard;
using Xunit;

namespace Switchboard.Tests;

/// <summary>Restarting after the graphics driver resets (WPF's render thread dies and every window draws blank).</summary>
public class RecoveryTests
{
    [Theory]
    [InlineData(unchecked((int)0x88980406), true)]    // UCEERR_RENDERTHREADFAILURE
    [InlineData(unchecked((int)0x88980403), true)]    // another UCEERR_ error
    [InlineData(unchecked((int)0x80263001), false)]   // desktop composition disabled: WPF copes with that
    [InlineData(unchecked((int)0x80004005), false)]   // any other COM failure
    public void Only_render_thread_errors_trigger_a_restart(int hresult, bool restart)
    {
        Assert.Equal(restart, App.IsRenderFailure(new COMException("x", hresult)));
        Assert.Equal(restart, App.IsRenderFailure(new InvalidOperationException("wrapped", new COMException("x", hresult))));
    }

    [Fact]
    public void Ordinary_errors_never_restart() => Assert.False(App.IsRenderFailure(new NullReferenceException()));

    [Fact]
    public void Only_restarts_in_the_last_half_hour_count()
    {
        var now = new DateTime(2026, 12, 9, 20, 0, 0, DateTimeKind.Utc);
        var lines = new[]
        {
            now.AddMinutes(-45).Ticks.ToString(),   // too old
            now.AddMinutes(-20).Ticks.ToString(),
            now.AddMinutes(-1).Ticks.ToString(),
            "not a number",
            now.AddMinutes(5).Ticks.ToString(),     // clock went back: ignore
        };
        Assert.Equal(2, App.RecentRecoveries(lines, now).Count);
    }
}
