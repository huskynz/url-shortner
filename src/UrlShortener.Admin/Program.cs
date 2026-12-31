using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using UrlShortener.Admin.Auth;
using UrlShortener.Admin.Components;
using UrlShortener.Shared;
using UrlShortener.Shared.Auth;
using UrlShortener.Shared.Hosting;
using UrlShortener.Api;
using UrlShortener.Admin.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddUrlShortenerHostOptions(builder.Configuration);
builder.Services.AddHttpClient<AdminReadClient>(http => http.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
    .RedactLoggedHeaders(new[] { "Cookie", "Set-Cookie", "X-CSRF-Token", UrlShortener.Shared.Models.PublicTraffic.AdminServiceHeader });
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ISessionValidator>(services => services.GetRequiredService<AdminReadClient>());

// Browser cookie authentication, using this host's own Data Protection key ring.
builder.Services.AddSharedDataProtection(builder.Configuration);
builder.Services.AddAuthentication(AuthConstants.CookieScheme)
    .AddSharedCookie(builder.Configuration, (http, user, ct) =>
        http.RequestServices.GetRequiredService<ISessionValidator>().CheckAsync(user, ct));
builder.Services.Configure<CookieAuthenticationOptions>(AuthConstants.CookieScheme, SessionUnavailablePage.Use);
builder.Services.AddUrlShortenerAuthorization(AuthConstants.CookieScheme);

// Flow the cookie identity into the interactive Blazor circuit.
builder.Services.AddScoped<AuthenticationStateProvider, RevalidatingAuthStateProvider>();
builder.Services.AddScoped<CircuitHandler, SessionCircuitHandler>();
builder.Services.AddScoped<UrlShortener.Admin.Services.AdminActionGuard>();
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

static Task CheckApi(IServiceProvider services, CancellationToken ct) => services.GetRequiredService<AdminReadClient>().CheckReady(ct);

if (args.Contains("--check-schema", StringComparer.Ordinal))
{
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await CheckApi(app.Services, timeout.Token);
        Console.WriteLine("API readiness check passed.");
        Environment.ExitCode = 0;
    }
    catch (Exception ex) { Console.Error.WriteLine($"API readiness check failed: {BackendPreflight.SafeMessage(ex)}"); Environment.ExitCode = 1; }
    return;
}

app.UseForwardedHeaders();
app.UseOperationalEndpoints(OperationalEndpoints.PrivateRobots, CheckApi);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// Scheme/client identity come only from explicitly configured trusted proxies.
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (http, next) =>
{
    if (http.Request.Path.StartsWithSegments("/admin/api") || http.Request.Path.StartsWithSegments("/admin/api-assets"))
        http.Response.Headers.CacheControl = "no-store";
    await next(http);
});
app.UseAntiforgery();

app.MapStaticAssets();
app.MapAuthEndpoints();
app.MapApiExplorerAssets();
// The specification is generated from the API assembly without contacting it.
// It is never placed in wwwroot or mapped by the API/Public hosts.
app.MapGet("/openapi/v1.json", async (HttpContext http) =>
{
    http.Response.Headers.CacheControl = "no-store";
    return Results.Text(await ApiSpecification.Generate(http.RequestAborted), "application/json");
}).RequireAuthorization(AuthConstants.AdminSessionPolicy);
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

public partial class Program { }
