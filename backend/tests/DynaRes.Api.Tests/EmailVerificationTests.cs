using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DynaRes.Api.Controllers;
using DynaRes.Application.Abstractions;
using DynaRes.Application.Accounts;
using DynaRes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DynaRes.Api.Tests;

/// <summary>Covers Auth:RequireEmailVerification. The shared factory turns it on; these hosts turn it off.</summary>
[Collection(nameof(DatabaseCollection))]
public sealed class EmailVerificationTests(AuthApiFactory factory)
{
    private const string Password = "Str0ngPassw0rd";
    private const string Setting = "Auth:RequireEmailVerification";

    private static string NewEmail() => $"verify-{Guid.NewGuid():N}@example.com";

    private WebApplicationFactory<Program> Off(Action<IWebHostBuilder>? configure = null) =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting(Setting, "false");
            configure?.Invoke(b);
        });

    private static HttpClient Client(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-DynaRes-Client", "web");
        return client;
    }

    private static Task<HttpResponseMessage> Register(HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "Pat" });

    private static Task<HttpResponseMessage> Login(HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private static Task<HttpResponseMessage> Forgot(HttpClient client, string email) =>
        client.PostAsJsonAsync("/api/auth/forgot-password", new { email });

    private static async Task<string> Code(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    private static Task<HttpResponseMessage> Profile(HttpClient client, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/profile");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> Refresh(HttpClient client, HttpResponseMessage signedIn)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", signedIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        return client.SendAsync(request);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    [InlineData("Production")]
    public async Task Verification_is_off_by_default_and_the_api_starts_without_smtp(string environment)
    {
        await using var host = Bare(environment);
        var settings = await host.CreateClient().GetFromJsonAsync<AuthSettings>("/api/auth/settings");
        Assert.False(settings!.RequireEmailVerification);
        Assert.Equal(environment == "Development", settings.PasswordResetAvailable);
    }

    [Fact]
    public async Task Turning_verification_on_still_requires_smtp()
    {
        await using var host = Bare("Production", (Setting, "true"));
        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());
        Assert.Contains("Email:Smtp:Host", error.ToString());

        await using var ready = Bare("Production", (Setting, "true"), ("Email:Smtp:Host", "smtp.example.com"));
        var settings = await ready.CreateClient().GetFromJsonAsync<AuthSettings>("/api/auth/settings");
        Assert.Equal(new AuthSettings(true, true), settings);
    }

    [Fact]
    public async Task Sign_up_starts_a_session_without_email_and_leaves_the_account_unverified()
    {
        await using var host = Off();
        var client = Client(host);
        var email = NewEmail();

        var response = await Register(client, email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = (await response.Content.ReadFromJsonAsync<SessionResponse>())!;
        Assert.False(session.User.EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, (await Profile(client, session.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Refresh(client, response)).StatusCode);

        await client.PostAsJsonAsync("/api/auth/resend-verification", new { email });
        Assert.Empty(factory.Emails.For(email));
        using var scope = host.Services.CreateScope();
        Assert.False((await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync(u => u.Email == email)).EmailConfirmed);
    }

    [Fact]
    public async Task Sign_up_with_a_used_email_is_refused_and_signs_nobody_in()
    {
        await using var host = Off();
        var client = Client(host);
        var email = NewEmail();
        await Register(client, email);

        var again = await Register(client, email.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("EmailTaken", await Code(again));
        Assert.False(again.Headers.Contains("Set-Cookie"));
        Assert.Contains("already exists", await again.Content.ReadAsStringAsync());
        Assert.Empty(factory.Emails.For(email));
    }

    [Fact]
    public async Task Sign_up_keeps_password_rules_client_header_and_rate_limits()
    {
        await using var host = Off(b =>
        {
            b.UseSetting("RateLimits:Enabled", "true");
            b.UseSetting("RateLimits:Email", "3");
        });
        var client = Client(host);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(client, NewEmail(), "weak")).StatusCode);

        var bare = await Register(host.CreateClient(), NewEmail());
        Assert.Equal(HttpStatusCode.BadRequest, bare.StatusCode);
        Assert.False(bare.Headers.Contains("Set-Cookie"));

        Assert.Equal(HttpStatusCode.OK, (await Register(client, NewEmail())).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Register(client, NewEmail())).StatusCode);
    }

    [Fact]
    public async Task Older_unverified_accounts_can_log_in_only_with_the_right_password()
    {
        var email = NewEmail();
        var on = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(on, email)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Login(on, email)).StatusCode);

        await using var host = Off();
        var client = Client(host);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(client, email, "Wr0ngPassword")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(client, email)).StatusCode);
    }

    [Fact]
    public async Task Turning_verification_back_on_asks_skipped_accounts_to_verify()
    {
        await using var host = Off();
        var email = NewEmail();
        var signedUp = await Register(Client(host), email);
        var session = (await signedUp.Content.ReadFromJsonAsync<SessionResponse>())!;

        var on = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Profile(on, session.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(on, signedUp)).StatusCode);
        var login = await Login(on, email);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal("EmailNotConfirmed", await Code(login));

        await on.PostAsJsonAsync("/api/auth/resend-verification", new { email });
        var (userId, token) = factory.Emails.LastLink(email);
        Assert.Equal(HttpStatusCode.NoContent, (await on.PostAsJsonAsync("/api/auth/verify-email", new { userId, token })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(on, email)).StatusCode);
    }

    [Fact]
    public async Task Password_reset_still_works_when_email_is_set_up()
    {
        await using var host = Off();
        var client = Client(host);
        var email = NewEmail();
        await Register(client, email);

        Assert.Equal(HttpStatusCode.Accepted, (await Forgot(client, email)).StatusCode);
        var (userId, token) = factory.Emails.LastLink(email);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync("/api/auth/reset-password", new { userId, token, newPassword = "N3wPassword" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(client, email, "N3wPassword")).StatusCode);
    }

    [Fact]
    public async Task Password_reset_without_email_gives_every_address_the_same_answer()
    {
        await using var host = Off(b => b.UseSetting("Email:Provider", "Smtp"));
        var client = Client(host);
        var email = NewEmail();
        await Register(client, email);

        var known = await Forgot(client, email);
        var unknown = await Forgot(client, NewEmail());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, known.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unknown.StatusCode);
        Assert.Equal("EmailUnavailable", await Code(known));
        Assert.Equal("EmailUnavailable", await Code(unknown));
        Assert.Empty(factory.Emails.For(email));
        Assert.Equal(HttpStatusCode.OK, (await Login(client, email)).StatusCode);
    }

    [Fact]
    public async Task A_failed_reset_email_does_not_reveal_the_account()
    {
        await using var host = Off(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender, BrokenEmailSender>();
        }));
        var client = Client(host);
        var email = NewEmail();
        await Register(client, email);

        var known = await Forgot(client, email);
        var unknown = await Forgot(client, NewEmail());
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await known.Content.ReadAsStringAsync());
    }

    /// <summary>A host with the shipped settings, so defaults are not hidden by the shared factory.</summary>
    private static WebApplicationFactory<Program> Bare(string environment, params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(environment);
            b.UseSetting("ConnectionStrings:Default", "Server=127.0.0.1;Port=1;Database=dynares;User=test;Connection Timeout=1");
            b.UseSetting("Auth:SigningKey", new string('k', 48));
            b.UseSetting("Auth:FrontendBaseUrl", "https://app.example.com");
            foreach (var (key, value) in settings)
            {
                b.UseSetting(key, value);
            }
        });

    private sealed class BrokenEmailSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException($"Could not send to {message.To}");
    }
}
