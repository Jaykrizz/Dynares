using System.Security.Claims;
using System.Security.Cryptography;
using DynaRes.Application.Accounts;
using DynaRes.Infrastructure.Email;
using DynaRes.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DynaRes.Api.Auth;

public static class AuthSetup
{
    public static IServiceCollection AddDynaResAuth(this IServiceCollection services, IHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            // A throwaway key keeps local runs simple. Access tokens end when the API restarts.
            var devKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            services.PostConfigure<AuthOptions>(o =>
            {
                if (string.IsNullOrEmpty(o.SigningKey))
                {
                    o.SigningKey = devKey;
                }
            });
        }

        services.AddOptions<RefreshCookieOptions>().BindConfiguration(RefreshCookieOptions.Section);
        services.AddSingleton<RefreshCookie>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, auth) =>
            {
                var o = auth.Value;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = o.Issuer,
                    ValidAudience = o.Audience,
                    IssuerSigningKey = AuthClaims.CreateSigningKey(o),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal!;
                        var service = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
                        var stamp = principal.FindFirstValue(AuthClaims.SessionStamp) ?? "";
                        if (!Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId)
                            || !await service.IsSessionValidAsync(userId, stamp, context.HttpContext.RequestAborted))
                        {
                            context.Fail("The session is no longer valid.");
                        }
                    },
                };
            });

        services.AddAuthorization();

        return services;
    }

    public static void ValidateAuthConfiguration(this WebApplication app)
    {
        var auth = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
        AuthClaims.CreateSigningKey(auth);
        if (!Uri.TryCreate(auth.FrontendBaseUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("'Auth:FrontendBaseUrl' must be an absolute URL.");
        }

        var email = app.Services.GetRequiredService<IOptions<EmailOptions>>().Value;
        var isFile = email.Provider.Equals("File", StringComparison.OrdinalIgnoreCase);
        var isSmtp = email.Provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase);
        if (!isFile && !isSmtp)
        {
            throw new InvalidOperationException("'Email:Provider' must be 'File' or 'Smtp'.");
        }

        if (!email.CanSend)
        {
            if (auth.RequireEmailVerification)
            {
                throw new InvalidOperationException("'Email:Smtp:Host' is required when using SMTP.");
            }

            app.Logger.LogWarning("Email is not set up, so password reset is unavailable.");
        }

        var cookie = app.Services.GetRequiredService<IOptions<RefreshCookieOptions>>().Value;
        if (cookie.SameSite == SameSiteMode.None && !cookie.Secure)
        {
            throw new InvalidOperationException("A SameSite=None refresh cookie must also be Secure.");
        }
    }

    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
}
