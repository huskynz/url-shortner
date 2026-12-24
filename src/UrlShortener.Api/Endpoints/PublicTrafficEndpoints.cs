using System.Net;
using Microsoft.EntityFrameworkCore;
using UrlShortener.Shared.Data;
using UrlShortener.Shared.Entities;
using UrlShortener.Shared.Models;
using UrlShortener.Shared.Services;

namespace UrlShortener.Api.Endpoints;

internal static class PublicTrafficEndpoints
{
    public static void MapPublicTraffic(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/public/traffic").RequireRateLimiting("public-traffic");
        group.MapGet("/connection", () => Results.NoContent()).RequireRateLimiting("public-connection").Produces(204)
            .WithSummary("Public host only: validate backend credentials");
        group.MapGet("/metadata", async (string path, RedirectService redirects, CancellationToken ct) =>
        {
            if (path.Length > 256) return Results.NotFound();
            var link = await redirects.FetchUrlByShortPathAsync(path, ct);
            return link is null ? Results.NotFound() : Results.Ok(new PublicLinkMetadata(link.IsPrivate, link.Deprecated));
        }).Produces<PublicLinkMetadata>().WithSummary("Public host only: safe alias metadata");

        group.MapPost("/resolve", async (PublicTraffic request, RedirectService redirects, VisitLogger visits,
            IDbContextFactory<AppDbContext> db, CancellationToken ct) =>
        {
            if (request.Path is not { Length: > 0 and <= 256 }) return Results.NotFound();
            await Claim(db, request, "resolve", ct);
            var result = await redirects.FetchRedirectUrlAsync(request.Path, ct);
            if (result is null) return Results.NotFound();
            if (result.Unavailable) throw new ApiFault(503, "redirect_unavailable", "Link temporarily unavailable.");
            if (result.LinkId is not null)
                await visits.LogUserDataAsync(request.Path, Ip(request), request.UserAgent, ct, result.LinkId);
            return Results.Ok(result);
        }).Produces<RedirectPayload>().WithSummary("Public host only: admit a redirect once");

        group.MapPost("/password", async (PublicTraffic request, UrlAdminService urls,
            IDbContextFactory<AppDbContext> db, HttpContext http, CancellationToken ct) =>
        {
            await Claim(db, request, "password", ct);
            var result = await urls.VerifyPasswordAsync(request.Path, request.Password, ct,
                visitor: new VisitorInfo(Ip(request), request.UserAgent));
            if (!result.Ok)
            {
                if (result.Status == 429) http.Response.Headers.RetryAfter = "300";
                throw new ApiFault(result.Status == 429 ? 429 : 401, "invalid_link_proof",
                    result.Status == 429 ? AuthenticationAttemptLimiter.Error : "Invalid password or unavailable link.");
            }
            return Results.Ok(new PasswordAdmission(true, result.Value!));
        }).Produces<PasswordAdmission>().WithSummary("Public host only: verify and admit a password-protected alias once");

        group.MapPost("/directory-view", async (PublicTraffic request, VisitLogger visits,
            IDbContextFactory<AppDbContext> db, CancellationToken ct) =>
        {
            await Claim(db, request, "directory-view", ct);
            await visits.LogUserDataAsync("urls", Ip(request), request.UserAgent, ct);
            return Results.NoContent();
        }).Produces(204).WithSummary("Public host only: count one directory navigation");
    }

    private static string? Ip(PublicTraffic request) => IPAddress.TryParse(request.IpAddress, out var ip) ? ip.ToString() : null;

    private static async Task Claim(IDbContextFactory<AppDbContext> factory, PublicTraffic request, string route, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (request.Id == Guid.Empty || request.SentAt < now.AddMinutes(-2) || request.SentAt > now.AddSeconds(30))
            throw new ApiFault(400, "invalid_traffic_id", "A current traffic request identifier is required.");
        await using var db = await factory.CreateDbContextAsync(ct);
        db.ApiIdempotency.Add(new ApiIdempotency { Actor = PublicTraffic.Actor, Route = route,
            Key = request.Id.ToString("N"), Fingerprint = "at-most-once", ResourceId = request.Id, CreatedAt = now });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (InputValidation.IsUniqueConflict(ex))
        {
            // Do not replay a redirect target that may have since changed or been made private.
            throw new ApiFault(409, "traffic_already_received", "This traffic request was already received.");
        }
    }
}
