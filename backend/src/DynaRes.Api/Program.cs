using DynaRes.Api.Auth;
using System.Net;
using DynaRes.Api.Health;
using DynaRes.Api.Security;
using DynaRes.Application;
using DynaRes.Infrastructure;
using DynaRes.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

// "--migrate" applies pending database migrations and exits. The Docker migrate service uses it.
var migrateOnly = args.Contains("--migrate");
var builder = WebApplication.CreateBuilder(migrateOnly ? args.Where(a => a != "--migrate").ToArray() : args);
var config = builder.Configuration;

if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o =>
    {
        o.IncludeScopes = true;
        o.UseUtcTimestamp = true;
    });
}

builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = 1024 * 1024;
});

// Every controller endpoint requires a signed-in user unless it is marked [AllowAnonymous].
builder.Services.AddControllers(options =>
    options.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())));
builder.Services.Configure<JsonOptions>(o => o.AllowInputFormatterExceptionMessages = false);
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    c.ProblemDetails.Extensions["traceId"] = SecurityMiddleware.TraceId(c.HttpContext);
    c.ProblemDetails.Detail = c.ProblemDetails.Status >= 500 ? null : c.ProblemDetails.Detail;
});
builder.Services.AddExceptionHandler<SafeExceptionHandler>();
builder.Services.AddDynaResRateLimits(config);

var proxies = config.GetSection("Proxy:KnownProxies").Get<string[]>() ?? [];
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Clear();
    foreach (var proxy in proxies)
    {
        o.KnownProxies.Add(IPAddress.Parse(proxy));
    }
});
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "DynaRes API";
    document.Info.Description = "API for the DynaRes resume builder.";
    document.Components ??= new OpenApiComponents();
    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
    document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
    };
    document.Security ??= [];
    document.Security.Add(new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
    });
    return Task.CompletedTask;
}));

builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
builder.Services.AddDynaResAuth(builder.Environment);

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    var origins = CorsOrigins.Read(config);
    policy.WithOrigins(origins)
        .WithHeaders("Authorization", "Content-Type", "Accept", RequireClientHeaderAttribute.HeaderName)
        .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
        .AllowCredentials()
        .WithExposedHeaders("Content-Disposition", "Retry-After");
}));

var app = builder.Build();

// Fail fast at startup when required settings are missing.
DynaRes.Infrastructure.DependencyInjection.GetConnectionString(app.Configuration);

if (migrateOnly)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    app.Logger.LogInformation("Database migrations are up to date.");
    return;
}

app.ValidateAuthConfiguration();
CorsOrigins.Read(app.Configuration);

if (proxies.Length > 0)
{
    app.UseForwardedHeaders();
}

app.UseSecurityHeaders();
app.UseRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Configuration.GetValue<bool>("ApiDocs:Enabled"))
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "DynaRes API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "DynaRes API";
    });
}

if (app.Environment.IsProduction())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = HealthResponseWriter.WriteAsync,
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = HealthResponseWriter.WriteAsync,
});
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = HealthResponseWriter.WriteAsync,
});

app.Run();

public partial class Program;
