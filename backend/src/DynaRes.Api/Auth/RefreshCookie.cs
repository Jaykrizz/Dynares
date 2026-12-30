using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace DynaRes.Api.Auth;

public sealed class RefreshCookieOptions
{
    public const string Section = "Auth:RefreshCookie";

    public string Name { get; set; } = "dynares_refresh";
    public bool Secure { get; set; } = true;
    public SameSiteMode SameSite { get; set; } = SameSiteMode.Strict;
    public string? Domain { get; set; }
}

public sealed class RefreshCookie(IOptions<RefreshCookieOptions> options)
{
    private readonly RefreshCookieOptions _options = options.Value;

    public string? Read(HttpRequest request) => request.Cookies[_options.Name];

    public void Write(HttpResponse response, string token, DateTime expiresAtUtc)
    {
        var cookie = Build();
        cookie.Expires = new DateTimeOffset(expiresAtUtc, TimeSpan.Zero);
        response.Cookies.Append(_options.Name, token, cookie);
    }

    public void Clear(HttpResponse response) => response.Cookies.Delete(_options.Name, Build());

    private CookieOptions Build() => new()
    {
        HttpOnly = true,
        Secure = _options.Secure,
        SameSite = _options.SameSite,
        Domain = string.IsNullOrEmpty(_options.Domain) ? null : _options.Domain,
        Path = "/api/auth",
        IsEssential = true,
    };
}

/// <summary>
/// Blocks cross-site form posts to cookie-based endpoints. Browsers only send this custom
/// header from another origin after a CORS preflight, which only allowed origins pass.
/// </summary>
public sealed class RequireClientHeaderAttribute : ActionFilterAttribute
{
    public const string HeaderName = "X-DynaRes-Client";

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!IsPresent(context.HttpContext.Request))
        {
            context.Result = Missing();
        }
    }

    public static bool IsPresent(HttpRequest request) => request.Headers[HeaderName] == "web";

    public static BadRequestObjectResult Missing() => new(new ProblemDetails
    {
        Status = StatusCodes.Status400BadRequest,
        Title = "Missing client header.",
    });
}
