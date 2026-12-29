namespace DynaRes.Api.Security;

public static class CorsOrigins
{
    /// <summary>Reads allowed origins and refuses wildcards or anything that is not a plain origin.</summary>
    public static string[] Read(IConfiguration config)
    {
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        foreach (var origin in origins)
        {
            if (origin.Contains('*')
                || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || !string.Equals(uri.GetLeftPart(UriPartial.Authority), origin, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"'Cors:AllowedOrigins' entry '{origin}' must be a single origin such as https://app.example.com.");
            }
        }

        return origins;
    }
}
