using UrlShortener.Public.Components;
using UrlShortener.Public.Services;
using UrlShortener.Shared;
using UrlShortener.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddUrlShortenerHostOptions(builder.Configuration);
builder.Services.AddSingleton<VisitorLimiter>();
builder.Services.AddTransient<VisitorLimitHandler>();
builder.Services.AddHttpClient<PublicDirectoryClient>(http => http.Timeout = TimeSpan.FromSeconds(4))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
    .AddHttpMessageHandler<VisitorLimitHandler>()
    .RedactLoggedHeaders(new[] { UrlShortener.Shared.Models.PublicTraffic.ServiceHeader });
builder.Services.AddHttpClient<PublicTrafficClient>(http => http.Timeout = TimeSpan.FromSeconds(4))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
    .AddHttpMessageHandler<VisitorLimitHandler>()
    .RedactLoggedHeaders(new[] { UrlShortener.Shared.Models.PublicTraffic.ServiceHeader });
builder.Services.AddHttpContextAccessor();

var app = builder.Build();

if (args.Contains("--check-schema", StringComparer.Ordinal))
{
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await app.Services.GetRequiredService<PublicTrafficClient>().CheckReady(timeout.Token);
        Console.WriteLine("API readiness check passed.");
        Environment.ExitCode = 0;
    }
    catch (Exception ex) { Console.Error.WriteLine($"API readiness check failed: {BackendPreflight.SafeMessage(ex)}"); Environment.ExitCode = 1; }
    return;
}

app.UseForwardedHeaders();
app.UseOperationalEndpoints(OperationalEndpoints.PublicRobots,
    (services, ct) => services.GetRequiredService<PublicTrafficClient>().CheckReady(ct));
// A page view is one successful HTTP GET, not each component lifecycle instance.
// Hydration/reconnect uses /_blazor and never fabricates an unknown visitor here.
app.Use(async (http, next) =>
{
    var listing = HttpMethods.IsGet(http.Request.Method)
        && string.Equals(http.Request.Path.Value?.TrimEnd('/'), "/urls", StringComparison.OrdinalIgnoreCase);
    await next(http);
    if (listing && http.Response.StatusCode is >= 200 and < 300)
    {
        try
        {
            await http.RequestServices.GetRequiredService<PublicTrafficClient>().RecordDirectoryView(http.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ListingVisits")
                .LogWarning("Listing visit enqueue failed; page response preserved.");
        }
    }
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// Scheme/client identity come only from explicitly configured trusted proxies.
app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

public partial class Program { }
