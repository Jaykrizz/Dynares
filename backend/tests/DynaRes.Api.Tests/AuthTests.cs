using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DynaRes.Api.Controllers;
using DynaRes.Application.Accounts;

namespace DynaRes.Api.Tests;

[Collection(nameof(DatabaseCollection))]
public sealed class AuthTests(AuthApiFactory factory)
{
    private const string Password = "Str0ngPassw0rd";
    private readonly HttpClient _client = factory.CreateApiClient();

    private sealed record Session(string Email, string AccessToken, string RefreshCookie, UserProfile User);

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private Task<HttpResponseMessage> Register(string email, string password = Password) =>
        _client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "Test User" });

    private Task<HttpResponseMessage> Login(string email, string password = Password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private async Task Verify(string email)
    {
        var (userId, token) = factory.Emails.LastLink(email);
        var response = await _client.PostAsJsonAsync("/api/auth/verify-email", new { userId, token });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<Session> SignUp(string? email = null)
    {
        email ??= NewEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(email)).StatusCode);
        await Verify(email);
        return await ReadSession(email, await Login(email));
    }

    private static async Task<Session> ReadSession(string email, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<SessionResponse>())!;
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("dynares_refresh="));
        return new Session(email, body.AccessToken, cookie.Split(';')[0], body.User);
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string path, string? accessToken = null, string? cookie = null, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private async Task<HttpStatusCode> Status(string path, string? accessToken = null) =>
        (await Send(HttpMethod.Get, path, accessToken)).StatusCode;

    private Task<HttpResponseMessage> Refresh(string cookie) => Send(HttpMethod.Post, "/api/auth/refresh", cookie: cookie);

    [Theory]
    [InlineData("/api/account/profile")]
    [InlineData("/api/resumes")]
    public async Task Private_endpoints_reject_anonymous_and_forged_requests(string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(path));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(path, "not-a-real-token"));
    }

    [Fact]
    public async Task User_can_register_verify_sign_in_and_reach_private_endpoints()
    {
        var session = await SignUp();

        Assert.Equal(session.Email, session.User.Email);
        Assert.True(session.User.EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, await Status("/api/account/profile", session.AccessToken));
        Assert.Equal(HttpStatusCode.OK, await Status("/api/resumes", session.AccessToken));
    }

    [Fact]
    public async Task Login_requires_verified_email_and_correct_password()
    {
        var email = NewEmail();
        await Register(email);
        Assert.Equal(HttpStatusCode.Forbidden, (await Login(email)).StatusCode);

        await Verify(email);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(email, "Wr0ngPassword")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(email)).StatusCode);
    }

    [Fact]
    public async Task Registration_rejects_weak_passwords_and_hides_existing_accounts()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Register(NewEmail(), "weak")).StatusCode);

        var session = await SignUp();
        Assert.Equal(HttpStatusCode.Accepted, (await Register(session.Email)).StatusCode);
        Assert.Equal(2, factory.Emails.For(session.Email).Count);
    }

    [Fact]
    public async Task Invalid_verification_link_is_rejected()
    {
        var email = NewEmail();
        await Register(email);
        var (userId, _) = factory.Emails.LastLink(email);
        var response = await _client.PostAsJsonAsync("/api/auth/verify-email", new { userId, token = "bogus" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_cookie_is_http_only_and_rotates()
    {
        var session = await SignUp();
        var response = await Refresh(session.RefreshCookie);
        var header = response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        Assert.Contains("httponly", header);
        Assert.Contains("samesite=strict", header);
        Assert.Contains("path=/api/auth", header);

        var next = await ReadSession(session.Email, response);
        Assert.NotEqual(session.RefreshCookie, next.RefreshCookie);
        Assert.Equal(HttpStatusCode.OK, await Status("/api/account/profile", next.AccessToken));
    }

    [Fact]
    public async Task Reusing_a_refresh_token_ends_the_session()
    {
        var session = await SignUp();
        var next = await ReadSession(session.Email, await Refresh(session.RefreshCookie));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(session.RefreshCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(next.RefreshCookie)).StatusCode);
    }

    [Fact]
    public async Task Refresh_requires_the_client_header()
    {
        var session = await SignUp();
        using var bare = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", session.RefreshCookie);
        Assert.Equal(HttpStatusCode.BadRequest, (await bare.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var session = await SignUp();
        var response = await Send(HttpMethod.Post, "/api/auth/logout", cookie: session.RefreshCookie);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(session.RefreshCookie)).StatusCode);
    }

    [Fact]
    public async Task Password_reset_changes_password_and_ends_old_sessions()
    {
        var session = await SignUp();
        Assert.Equal(HttpStatusCode.Accepted,
            (await _client.PostAsJsonAsync("/api/auth/forgot-password", new { email = session.Email })).StatusCode);

        var (userId, token) = factory.Emails.LastLink(session.Email);
        var reset = new { userId, token, newPassword = "N3wPassword" };
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsJsonAsync("/api/auth/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/auth/reset-password", reset)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await Status("/api/account/profile", session.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(session.RefreshCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(session.Email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(session.Email, "N3wPassword")).StatusCode);
    }

    [Fact]
    public async Task Forgot_password_for_unknown_email_looks_the_same()
    {
        var email = NewEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await _client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).StatusCode);
        Assert.Empty(factory.Emails.For(email));
    }

    [Fact]
    public async Task Profile_can_be_updated_and_is_private_to_its_owner()
    {
        var alice = await SignUp();
        var bob = await SignUp();

        var update = await Send(HttpMethod.Put, "/api/account/profile", alice.AccessToken, body: new { displayName = "Alice" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var aliceProfile = await (await Send(HttpMethod.Get, "/api/account/profile", alice.AccessToken)).Content.ReadFromJsonAsync<UserProfile>();
        var bobProfile = await (await Send(HttpMethod.Get, "/api/account/profile", bob.AccessToken)).Content.ReadFromJsonAsync<UserProfile>();
        Assert.Equal("Alice", aliceProfile!.DisplayName);
        Assert.Equal(bob.Email, bobProfile!.Email);
        Assert.Equal("Test User", bobProfile.DisplayName);
    }

    [Fact]
    public async Task Deleting_an_account_needs_the_password_and_removes_access()
    {
        var session = await SignUp();

        var wrong = await Send(HttpMethod.Delete, "/api/account", session.AccessToken, body: new { password = "Wr0ngPassword" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var deleted = await Send(HttpMethod.Delete, "/api/account", session.AccessToken, body: new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await Status("/api/account/profile", session.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Refresh(session.RefreshCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(session.Email)).StatusCode);
    }

    [Fact]
    public async Task Repeated_failed_logins_lock_the_account()
    {
        var session = await SignUp();
        for (var i = 0; i < 5; i++)
        {
            await Login(session.Email, "Wr0ngPassword");
        }

        Assert.Equal(HttpStatusCode.Locked, (await Login(session.Email)).StatusCode);
    }
}
