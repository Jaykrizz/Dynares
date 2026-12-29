using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;

namespace DynaRes.Api.Security;

public sealed class RateLimitOptions
{
    public const string Section = "RateLimits";

    public bool Enabled { get; set; } = true;

    /// <summary>Requests per minute for each user or address.</summary>
    public int Global { get; set; } = 300;

    /// <summary>Sign-in and token checks per minute for each address.</summary>
    public int Auth { get; set; } = 20;

    /// <summary>Requests that send email per 15 minutes for each address.</summary>
    public int Email { get; set; } = 10;

    /// <summary>File downloads per minute for each user.</summary>
    public int Export { get; set; } = 30;

    /// <summary>Password-confirmed account actions per 15 minutes for each user.</summary>
    public int Sensitive { get; set; } = 10;
}

public static class RateLimits
{
    public const string Auth = "auth";
    public const string Email = "email";
    public const string Export = "export";
    public const string Sensitive = "sensitive";

    public static IServiceCollection AddDynaResRateLimits(this IServiceCollection services, IConfiguration config)
    {
        var o = config.GetSection(RateLimitOptions.Section).Get<RateLimitOptions>() ?? new();
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = async (context, ct) =>
            {
                var http = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                {
                    http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retry.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("DynaRes.Security")
                    .LogWarning("Rate limit reached on {Path}", http.Request.Path.Value);

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests. Please wait a moment and try again.",
                };
                problem.Extensions["code"] = "RateLimited";
                await http.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", ct);
            };

            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                http.Request.Path.StartsWithSegments("/health")
                    ? RateLimitPartition.GetNoLimiter("health")
                    : Window(o, Caller(http), o.Global, TimeSpan.FromMinutes(1)));

            limiter.AddPolicy(Auth, http => Window(o, Address(http), o.Auth, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(Email, http => Window(o, Address(http), o.Email, TimeSpan.FromMinutes(15)));
            limiter.AddPolicy(Export, http => Window(o, Caller(http), o.Export, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(Sensitive, http => Window(o, Caller(http), o.Sensitive, TimeSpan.FromMinutes(15)));
        });
        return services;
    }

    private static RateLimitPartition<string> Window(RateLimitOptions o, string key, int limit, TimeSpan window) =>
        o.Enabled
            ? RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 })
            : RateLimitPartition.GetNoLimiter(key);

    private static string Address(HttpContext http) => "ip:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown");

    private static string Caller(HttpContext http) =>
        http.User.FindFirstValue(JwtRegisteredClaimNames.Sub) is { } id ? "user:" + id : Address(http);
}
