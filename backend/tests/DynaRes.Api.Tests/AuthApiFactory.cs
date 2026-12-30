using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using DynaRes.Application.Abstractions;
using DynaRes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DynaRes.Api.Tests;

/// <summary>
/// Runs the API against an in-memory SQLite database, or against MySQL when
/// DYNARES_TEST_MYSQL holds a connection string to an empty test database.
/// </summary>
public sealed class AuthApiFactory : WebApplicationFactory<Program>
{
    private static readonly string? MySql = Environment.GetEnvironmentVariable("DYNARES_TEST_MYSQL");
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public CapturingEmailSender Emails { get; } = new();

    public AuthApiFactory()
    {
        _connection.Open();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (MySql is null)
        {
            db.Database.EnsureCreated();
        }
        else
        {
            db.Database.EnsureDeleted();
            db.Database.Migrate();
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", MySql ?? "Server=unused;Database=unused");
        builder.UseSetting("RateLimits:Enabled", "false");
        builder.UseSetting("Auth:RequireEmailVerification", "true");
        builder.UseSetting("Auth:SigningKey", new string('k', 48));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);

            if (MySql is null)
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
            }
        });
    }

    public HttpClient CreateApiClient()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-DynaRes-Client", "web");
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
        }
    }
}

public sealed partial class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    public IReadOnlyList<EmailMessage> For(string to) => _sent.Where(m => m.To == to).ToList();

    public (Guid UserId, string Token) LastLink(string to)
    {
        var match = LinkPattern().Match(For(to)[^1].Body);
        Assert.True(match.Success, "The email has no link.");
        return (Guid.Parse(match.Groups[1].Value), match.Groups[2].Value);
    }

    [GeneratedRegex(@"userId=([0-9a-f-]+)&token=([A-Za-z0-9_-]+)")]
    private static partial Regex LinkPattern();
}
