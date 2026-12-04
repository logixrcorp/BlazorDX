using Xunit;

namespace BlazorDX.Components.Tests;

/// <summary>
/// blazordx.com's HSTS header comes from the demo app, not from Cloudflare (DX-27).
/// The E2E server runs as Development over plain http, where UseHsts sends nothing, so this reads
/// Program.cs as text, as the other demo drift tests here do.
/// </summary>
public sealed class DemoHstsTests
{
    [Fact]
    public void The_demo_sends_hsts_for_a_year_with_subdomains()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "BlazorDX.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        string program = File.ReadAllText(Path.Combine(dir!.FullName, "samples", "BlazorDX.Demo", "BlazorDX.Demo", "Program.cs"));

        Assert.Contains("o.MaxAge = TimeSpan.FromDays(365);", program, StringComparison.Ordinal);
        Assert.Contains("o.IncludeSubDomains = true;", program, StringComparison.Ordinal);
        Assert.Contains("app.UseHsts();", program, StringComparison.Ordinal);
    }
}
