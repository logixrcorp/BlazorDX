extern alias demo;

using BlazorDX.Integrations.PowerBI;
using BlazorDX.Integrations.Reporting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BlazorDX.MockReportServer.Tests;

/// <summary>
/// The demo's report and Power BI clients call the in-process mocks at <see cref="MockReportServerExtensions.SelfBaseUrl"/>.
/// The old default was a fixed http://localhost:5296, which the container (port 8080) could not reach.
/// </summary>
public sealed class SelfBaseUrlTests
{
    [Theory]
    [InlineData("http://+:8080", null, "http://localhost:8080")]                                // the Dockerfile's ASPNETCORE_URLS
    [InlineData("https://localhost:7099;http://localhost:5296", null, "http://localhost:5296")] // the https launch profile
    [InlineData("http://127.0.0.1:6107", null, "http://127.0.0.1:6107")]                       // --urls
    [InlineData("http://[::]:80", null, "http://localhost:80")]
    [InlineData(null, "8080", "http://localhost:8080")]                                         // the aspnet image's ASPNETCORE_HTTP_PORTS
    [InlineData(null, null, "http://localhost:5000")]                                           // Kestrel's default
    public void Is_the_address_the_app_listens_on(string? urls, string? httpPorts, string expected)
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["urls"] = urls, ["http_ports"] = httpPorts })
            .Build();

        Assert.Equal(expected, MockReportServerExtensions.SelfBaseUrl(config));
    }

    // The demo's own Program.cs wiring, as the container runs it: port 8080, no Reporting: or PowerBI: overrides.
    // dx.sh up and CI's E2E set those overrides, so only this test reaches the defaults.
    [Fact]
    public void The_demo_calls_its_own_address_when_no_override_is_set()
    {
        using var factory = new WebApplicationFactory<demo::Program>()
            .WithWebHostBuilder(b => b.UseSetting("urls", "http://+:8080"));

        ReportingOptions reporting = factory.Services.GetRequiredService<ReportingOptions>();
        Assert.Equal("http://localhost:8080/ReportServer", reporting.ServerUrl);
        Assert.Equal("http://localhost:8080/reports", reporting.RestUrl);
        Assert.Equal("http://localhost:8080", factory.Services.GetRequiredService<PowerBiOptions>().ApiBaseUrl);
    }
}
