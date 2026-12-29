using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DynaRes.Api.Tests;

public sealed class ApiSmokeTests
{
    // Points at a closed local port, so these tests run without a MySQL server.
    private const string UnreachableDatabase = "Server=127.0.0.1;Port=1;Database=dynares;User=test;Connection Timeout=1";

    private static WebApplicationFactory<Program> CreateFactory(string environment) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:Default", UnreachableDatabase);
            builder.UseSetting("Auth:SigningKey", new string('k', 48));
            builder.UseSetting("Auth:FrontendBaseUrl", "http://localhost:4200");
            builder.UseSetting("Email:Provider", "File");
        });

    [Fact]
    public async Task Liveness_returns_ok()
    {
        await using var factory = CreateFactory("Development");
        var response = await factory.CreateClient().GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Readiness_reports_unavailable_database()
    {
        await using var factory = CreateFactory("Development");
        var response = await factory.CreateClient().GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("database", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Staging", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task Api_docs_follow_environment(string environment, HttpStatusCode expected)
    {
        await using var factory = CreateFactory(environment);
        var client = factory.CreateClient();
        Assert.Equal(expected, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(expected, (await client.GetAsync("/swagger/index.html")).StatusCode);
    }
}
