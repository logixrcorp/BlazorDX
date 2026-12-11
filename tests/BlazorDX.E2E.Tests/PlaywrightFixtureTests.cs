using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// CI must test, not skip (DX-54, TD-15): a fixture that reaches no server, or launches no browser, skips the
/// whole suite locally, and every job stayed green that way. Under <c>CI=true</c> it fails instead.
/// </summary>
public sealed class PlaywrightFixtureTests
{
    [Fact]
    public async Task Under_CI_a_fixture_that_reaches_no_server_fails_instead_of_skipping()
    {
        PlaywrightFixture fx = new() { BaseUrl = "http://127.0.0.1:1", FailWhenNotReady = true };

        InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(fx.InitializeAsync);

        Assert.Contains("No demo server reachable at http://127.0.0.1:1", ex.Message, StringComparison.Ordinal);
        Assert.False(fx.Ready);
    }
}
