using System.Security.Cryptography;
using System.Text;
using UrlShortener.Shared.Models;

namespace UrlShortener.Api;

internal static class BackendAccess
{
    public static IApplicationBuilder UseBackendAccess(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        if (!http.Request.Path.StartsWithSegments("/api/v1")) { await next(http); return; }
        var isPublic = http.Request.Path.StartsWithSegments("/api/v1/public");
        var config = http.RequestServices.GetRequiredService<IConfiguration>();
        var publicKey = config["BackendAuth:PublicKey"];
        var adminKey = config["BackendAuth:AdminKey"];
        var expected = isPublic ? publicKey : adminKey;
        var supplied = http.Request.Headers[isPublic ? PublicTraffic.ServiceHeader : PublicTraffic.AdminServiceHeader];
        if (http.Request.Headers.ContainsKey("Origin") || expected is not { Length: >= 32 and <= 256 }
            || string.Equals(publicKey, adminKey, StringComparison.Ordinal) || supplied.Count != 1
            || supplied[0] is not { Length: >= 32 and <= 256 } key
            || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(key))))
        {
            await ApiV1Runtime.Problem(http, 401, "backend_service_required", "Backend service authentication required.").ExecuteAsync(http);
            return;
        }
        await next(http);
    });
}
