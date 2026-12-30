namespace DynaRes.Infrastructure.Identity;

public sealed class AuthOptions
{
    public const string Section = "Auth";

    public string Issuer { get; set; } = "dynares-api";
    public string Audience { get; set; } = "dynares-web";

    /// <summary>Secret used to sign access tokens. Supplied through user secrets or environment variables.</summary>
    public string SigningKey { get; set; } = "";

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;

    /// <summary>
    /// When false, new accounts are signed in right away and no verification email is sent.
    /// They stay unverified, so turning this on later asks them to verify.
    /// </summary>
    public bool RequireEmailVerification { get; set; }

    /// <summary>Public URL of the web app, used in email links.</summary>
    public string FrontendBaseUrl { get; set; } = "";
}
