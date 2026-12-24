using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Antiforgery;
using UrlShortener.Admin.Services;
using UrlShortener.Shared.Auth;
using UrlShortener.Shared.Services;

namespace UrlShortener.Admin.Auth;

/// <summary>
/// Cookie sign-in/out endpoints. Sign-in must happen on a real HTTP request
/// (not over the SignalR circuit), so the /signin page posts here.
/// </summary>
public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/login", async (
            HttpContext http,
            [FromForm] string? email,
            [FromForm] string? password,
            [FromForm] string? callbackUrl,
            AdminReadClient auth) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var target = LoginCallback.SafeTarget(callbackUrl);
            AuthenticatedAdmin result;
            try { result = await auth.Login(email, password, http.RequestAborted, http.Connection.RemoteIpAddress?.ToString()); }
            catch (ApiFault ex) when (ex.Status == 429)
            {
                http.Response.Headers.RetryAfter = "300";
                return Results.Text(AuthenticationAttemptLimiter.Error, statusCode: 429);
            }
            catch (ApiFault ex) when (ex.Status == 401)
            {
                return Results.Redirect($"/signin?error=1&callbackUrl={Uri.EscapeDataString(target)}");
            }
            catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                return Results.Text("Sign-in is temporarily unavailable. Contact the administrator.", statusCode: 503);
            }

            var principal = CookieAuthExtensions.BuildAdminPrincipal(result.Id, result.Email, result.Role, result.Passset, result.SessionStamp);
            await http.SignInAsync(AuthConstants.CookieScheme, principal);
            return Results.LocalRedirect(target);
        });

        app.MapPost("/auth/logout", async (HttpContext http, IAntiforgery antiforgery) =>
        {
            try { await antiforgery.ValidateRequestAsync(http); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(); }
            await http.SignOutAsync(AuthConstants.CookieScheme);
            return Results.Redirect("/signin");
        });
    }
}
