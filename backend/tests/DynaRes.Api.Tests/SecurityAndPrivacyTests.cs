using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DynaRes.Api.Controllers;
using DynaRes.Api.Security;
using DynaRes.Application.Abstractions;
using DynaRes.Application.Accounts;
using DynaRes.Application.Resumes;
using DynaRes.Domain.Resumes;
using DynaRes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace DynaRes.Api.Tests;

[Collection(nameof(DatabaseCollection))]
public sealed class SecurityAndPrivacyTests(AuthApiFactory factory)
{
    private const string Password = "Str0ngPassw0rd";

    private async Task<(HttpClient Client, Guid UserId, string Email)> NewUser(WebApplicationFactory<Program>? host = null)
    {
        var client = Client(host ?? factory);
        var email = $"privacy-{Guid.NewGuid():N}@example.com";
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password, displayName = "Pat" })).EnsureSuccessStatusCode();
        var (userId, token) = factory.Emails.LastLink(email);
        (await client.PostAsJsonAsync("/api/auth/verify-email", new { userId, token })).EnsureSuccessStatusCode();
        var session = await (await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password })).Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return (client, userId, email);
    }

    private static HttpClient Client(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-DynaRes-Client", "web");
        return client;
    }

    private static async Task<ResumeDetail> CreateResume(HttpClient client, string title)
    {
        var response = await client.PostAsJsonAsync("/api/resumes", new CreateResumeCommand(title));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ResumeDetail>())!;
    }

    private static Task<HttpResponseMessage> Delete(HttpClient client, string path, string password) =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, path) { Content = JsonContent.Create(new { password }) });

    [Fact]
    public async Task Every_private_endpoint_requires_sign_in()
    {
        var anonymousAllowed = new HashSet<string> { nameof(AuthController)[..^10], nameof(SystemController)[..^10] };
        var client = factory.CreateApiClient();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .ToList();
        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints)
        {
            var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()!;
            if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                Assert.Contains(action.ControllerName, anonymousAllowed);
                continue;
            }

            var path = "/" + endpoint.RoutePattern.RawText!.Replace("{id:guid}", Guid.NewGuid().ToString()).Replace("{format}", "pdf");
            var method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods[0];
            var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) });
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path} returned {response.StatusCode}");
        }
    }

    [Fact]
    public async Task Users_cannot_reach_each_others_resumes()
    {
        var owner = await NewUser();
        var other = await NewUser();
        var resume = await CreateResume(owner.Client, "Private");
        var path = $"/api/resumes/{resume.Id}";

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.PutAsJsonAsync(path, new UpdateResumeCommand("X", "classic", resume.Content, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.PatchAsJsonAsync($"{path}/title", new RenameResumeCommand("X", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.PostAsJsonAsync($"{path}/duplicate", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.DeleteAsync($"{path}?version=1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"{path}/export/pdf")).StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await factory.CreateApiClient().GetAsync("/api/system/status");
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task Cors_allows_only_configured_origins()
    {
        var client = factory.CreateApiClient();
        async Task<HttpResponseMessage> Preflight(string origin)
        {
            var request = new HttpRequestMessage(HttpMethod.Options, "/api/resumes");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "GET");
            return await client.SendAsync(request);
        }

        Assert.Equal("http://localhost:4200", (await Preflight("http://localhost:4200")).Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False((await Preflight("https://elsewhere.example")).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("https://*.example.com")]
    [InlineData("https://app.example.com/path")]
    public void Unsafe_cors_origins_are_refused(string origin)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Cors:AllowedOrigins:0"] = origin }).Build();
        Assert.Throws<InvalidOperationException>(() => CorsOrigins.Read(config));
    }

    [Fact]
    public async Task Cookie_endpoints_require_the_client_header()
    {
        var client = factory.CreateClient();
        foreach (var path in new[] { "/api/auth/refresh", "/api/auth/logout" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(path, null)).StatusCode);
        }
    }

    [Fact]
    public async Task Sign_in_is_rate_limited()
    {
        await using var host = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("RateLimits:Enabled", "true");
            b.UseSetting("RateLimits:Auth", "2");
        });
        var client = Client(host);
        var body = new { email = "nobody@example.com", password = Password };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);

        var limited = await client.PostAsJsonAsync("/api/auth/login", body);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal("RateLimited", (await limited.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public async Task Unexpected_errors_hide_internal_details()
    {
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IDatabaseStatus>();
            s.AddScoped<IDatabaseStatus, FailingStatus>();
        }));
        var response = await Client(host).GetAsync("/api/system/status");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("internal-detail", text);
        Assert.DoesNotContain("Exception", text);
        Assert.True(JsonDocument.Parse(text).RootElement.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Malformed_json_is_rejected_without_type_names()
    {
        var response = await factory.CreateApiClient().PostAsync("/api/auth/login", new StringContent("{\"email\": 5}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("System.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Logs_leave_out_secrets_and_personal_content()
    {
        var logs = new CapturingLogs();
        await using var host = factory.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(logs)));
        var (client, userId, email) = await NewUser(host);
        await CreateResume(client, "Confidential Title");
        await client.GetAsync("/api/resumes?search=Confidential");

        var all = string.Join("\n", logs.Lines);
        Assert.Contains(userId.ToString(), all);
        Assert.Contains("HTTP POST", all);
        Assert.DoesNotContain(Password, all);
        Assert.DoesNotContain(email, all);
        Assert.DoesNotContain("Confidential", all);
        Assert.DoesNotContain(client.DefaultRequestHeaders.Authorization!.Parameter!, all);
    }

    [Fact]
    public async Task Account_export_contains_only_the_users_own_data()
    {
        var me = await NewUser();
        var other = await NewUser();
        await CreateResume(me.Client, "Mine");
        await CreateResume(other.Client, "Theirs");

        var response = await me.Client.GetAsync("/api/account/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("dynares-data.json", response.Content.Headers.ContentDisposition!.FileName);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
        var export = JsonSerializer.Deserialize<AccountDataExport>(text, JsonSerializerOptions.Web)!;
        Assert.Equal(me.Email, export.Account.Email);
        Assert.Equal("Mine", Assert.Single(export.Resumes).Title);
    }

    [Fact]
    public async Task Deleting_all_resumes_needs_the_password_and_keeps_the_account()
    {
        var me = await NewUser();
        var other = await NewUser();
        await CreateResume(me.Client, "One");
        await CreateResume(me.Client, "Two");
        await CreateResume(other.Client, "Theirs");

        Assert.Equal(HttpStatusCode.BadRequest, (await Delete(me.Client, "/api/account/resumes", "WrongPassw0rd")).StatusCode);
        var response = await Delete(me.Client, "/api/account/resumes", Password);
        Assert.Equal(2, (await response.Content.ReadFromJsonAsync<DeletedResumesResponse>())!.Deleted);

        Assert.Equal(0, (await me.Client.GetFromJsonAsync<PagedResult<ResumeSummary>>("/api/resumes"))!.TotalCount);
        Assert.Equal(1, (await other.Client.GetFromJsonAsync<PagedResult<ResumeSummary>>("/api/resumes"))!.TotalCount);
        Assert.Equal(HttpStatusCode.OK, (await me.Client.GetAsync("/api/account/profile")).StatusCode);
    }

    [Fact]
    public async Task Deleting_the_account_removes_resumes_and_sessions()
    {
        var me = await NewUser();
        await CreateResume(me.Client, "Gone");
        Assert.Equal(HttpStatusCode.NoContent, (await Delete(me.Client, "/api/account", Password)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Users.AnyAsync(u => u.Id == me.UserId));
        Assert.False(await db.Resumes.AnyAsync(r => r.UserId == me.UserId));
        Assert.False(await db.RefreshTokens.AnyAsync(t => t.UserId == me.UserId));
        Assert.Equal(HttpStatusCode.Unauthorized, (await me.Client.GetAsync("/api/account/profile")).StatusCode);
    }

    private sealed class FailingStatus : IDatabaseStatus
    {
        public Task<DatabaseStatus> GetAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("internal-detail");
    }

    private sealed class CapturingLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(Lines);

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Enqueue(formatter(state, exception) + exception);
        }
    }
}

public sealed class ResumeValidatorTests
{
    private static IReadOnlyDictionary<string, string[]> Check(ResumeContent content)
    {
        var v = new ResumeValidator();
        v.Content(content);
        return v.Errors;
    }

    [Fact]
    public void Default_content_is_valid() => Assert.Empty(Check(ResumeContent.CreateDefault()));

    [Fact]
    public void Control_characters_are_rejected_but_line_breaks_are_kept()
    {
        var ok = new ResumeContent { Sections = [new ResumeSection { Id = "s", Title = "S", Text = "a\nb\tc" }] };
        Assert.Empty(Check(ok));
        var bad = new ResumeContent { Contact = new ContactInfo { FullName = "a\u0000b" } };
        Assert.Contains("content.contact.fullName", Check(bad).Keys);
    }

    [Fact]
    public void Null_values_and_duplicate_ids_are_rejected()
    {
        var content = new ResumeContent
        {
            Contact = new ContactInfo { FullName = null! },
            Sections = [new ResumeSection { Id = "a", Title = "A" }, new ResumeSection { Id = "a", Title = "B" }],
        };
        var errors = Check(content);
        Assert.Contains("content.contact.fullName", errors.Keys);
        Assert.Contains("content.sections", errors.Keys);
    }

    [Fact]
    public void Links_must_be_web_addresses()
    {
        var content = new ResumeContent { Contact = new ContactInfo { Links = [new ContactLink { Id = "l", Url = "ftp://example.com" }] } };
        Assert.Contains("content.contact.links[0].url", Check(content).Keys);
    }
}
