using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using UrlShortener.Api.Endpoints;
using UrlShortener.Shared.Auth;
using UrlShortener.Shared.Entities;
using UrlShortener.Shared.Models;
using UrlShortener.Shared.Options;
using UrlShortener.Shared.Services;

namespace UrlShortener.Admin.Services;

public sealed class AdminReadClient(HttpClient http, IOptions<UrlShortenerOptions> settings,
    IOptionsMonitor<CookieAuthenticationOptions> cookies, IConfiguration config) : ISessionValidator
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public Task<AuthenticatedAdmin> Login(string? email, string? password, CancellationToken ct, string? clientAddress = null) =>
        Send<AuthenticatedAdmin>(null, HttpMethod.Post, "/auth/login", new AdminLogin(email, password, clientAddress), ct: ct);

    public async Task<bool> IsCurrentAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        if (principal.Identity?.IsAuthenticated != true) return false;
        try { await Send<object>(principal, HttpMethod.Get, "/auth/session", ct: ct); return true; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return false; }
    }

    public async Task CheckReady(CancellationToken ct)
    {
        await Send<object>(null, HttpMethod.Get, "/auth/connection", ct: ct);
        using var response = await http.GetAsync(BaseUrl() + "/health/ready", ct);
        response.EnsureSuccessStatusCode();
    }

    public Task ChangePassword(ClaimsPrincipal actor, string email, string password, string currentPassword) =>
        Send<object>(actor, HttpMethod.Post, "/me/change-password", new PasswordChange(currentPassword, password, email));

    public Task<PageResult<UserView>> Users(ClaimsPrincipal actor, int page, string? search, string? role) =>
        Get<PageResult<UserView>>(actor, QueryHelpers.AddQueryString(Page("/users", page, 50), new Dictionary<string, string?>
        { ["search"] = search, ["role"] = role }));
    public Task<UserView> CreateUser(ClaimsPrincipal actor, UserCreate body) => Send<UserView>(actor, HttpMethod.Post, "/users", body);
    public Task<UserView> UpdateRole(ClaimsPrincipal actor, Guid id, string role) => Send<UserView>(actor, HttpMethod.Patch, $"/users/{id}", new UserPatch(role, null));
    public Task<object> DeleteUser(ClaimsPrincipal actor, Guid id) => Send<object>(actor, HttpMethod.Delete, $"/users/{id}");
    public Task<object> ResetPassword(ClaimsPrincipal actor, Guid id, string password) =>
        Send<object>(actor, HttpMethod.Post, $"/users/{id}/reset-password", new OwnerPasswordReset(password));

    public Task<PageResult<ApiKeyListItem>> Keys(ClaimsPrincipal actor, int page, string search) =>
        Get<PageResult<ApiKeyListItem>>(actor, QueryHelpers.AddQueryString(Page("/api-keys", page, 50), "search", search));
    public Task<IssuedApiKey> IssueKey(ClaimsPrincipal actor, KeyIssue body, string key) => Send<IssuedApiKey>(actor, HttpMethod.Post, "/api-keys", body, key: key);
    public Task<object> RevokeKey(ClaimsPrincipal actor, Guid id) => Send<object>(actor, HttpMethod.Post, $"/api-keys/{id}/revoke");

    public Task<AdminAnalyticsWorkspace> Stats(ClaimsPrincipal actor, int days, string resolution, string? path, bool refresh) =>
        Get<AdminAnalyticsWorkspace>(actor, QueryHelpers.AddQueryString("/analytics/workspace", new Dictionary<string, string?>
        { ["time_range"] = days.ToString(CultureInfo.InvariantCulture), ["resolution"] = resolution, ["path"] = path, ["refresh"] = refresh ? "true" : null }));

    public Task<AnalyticsDashboard> Dashboard(ClaimsPrincipal actor, int days) => Get<AnalyticsDashboard>(actor,
        "/analytics/dashboard?time_range=" + days.ToString(CultureInfo.InvariantCulture));

    public Task<PageResult<LinkView>> Warnings(ClaimsPrincipal actor) => Get<PageResult<LinkView>>(actor,
        "/links?page=1&page_size=10&status=warning");

    public Task<PageResult<LinkView>> ListLinks(ClaimsPrincipal actor, int page, string? search, string? status, string? privacy) =>
        Get<PageResult<LinkView>>(actor, QueryHelpers.AddQueryString(Page("/links", page, 50), new Dictionary<string, string?>
        { ["search"] = search, ["status"] = status, ["privacy"] = privacy }));
    public Task<LinkView> Link(ClaimsPrincipal actor, Guid id) => Get<LinkView>(actor, $"/links/{id}");
    public Task<LinkView> CreateLink(ClaimsPrincipal actor, LinkCreate body, string key) => Send<LinkView>(actor, HttpMethod.Post, "/links", body, key: key);
    public Task<LinkView> PatchLink(ClaimsPrincipal actor, Guid id, long version, LinkPatch body) =>
        Send<LinkView>(actor, HttpMethod.Patch, $"/links/{id}", body, version);
    public Task<LinkView> Archive(ClaimsPrincipal actor, Guid id, long version, bool archived) =>
        Send<LinkView>(actor, HttpMethod.Post, $"/links/{id}/{(archived ? "archive" : "restore")}", version: version);
    public Task DeleteLink(ClaimsPrincipal actor, Guid id, long version) => Send<object>(actor, HttpMethod.Delete, $"/links/{id}", version: version);
    public Task<PageResult<LinkRevision>> History(ClaimsPrincipal actor, Guid id, int page) => Get<PageResult<LinkRevision>>(actor, Page($"/links/{id}/history", page, 10));
    public Task<LinkView> RestoreRevision(ClaimsPrincipal actor, Guid id, long version, Guid revision) =>
        Send<LinkView>(actor, HttpMethod.Post, $"/links/{id}/history/{revision}/restore", version: version);
    public Task<LinkCheck> Check(ClaimsPrincipal actor, Guid id) => Send<LinkCheck>(actor, HttpMethod.Post, $"/links/{id}/check", new LinkCheckRequest(null));
    public Task<PageResult<ScheduledLinkChange>> Schedules(ClaimsPrincipal actor, Guid id, int page) =>
        Get<PageResult<ScheduledLinkChange>>(actor, Page($"/links/{id}/scheduled-changes", page, 10));
    public Task<ScheduledLinkChange> Schedule(ClaimsPrincipal actor, Guid id, long version, DestinationChange body, string key) =>
        Send<ScheduledLinkChange>(actor, HttpMethod.Post, $"/links/{id}/scheduled-changes", body, version, key);
    public Task CancelSchedule(ClaimsPrincipal actor, Guid id, Guid change) => Send<object>(actor, HttpMethod.Delete, $"/links/{id}/scheduled-changes/{change}");
    public Task<OperationView> PreviewBulk(ClaimsPrincipal actor, BulkPreview body) => Send<OperationView>(actor, HttpMethod.Post, "/bulk-operations/preview", body);
    public Task<OperationView> CommitBulk(ClaimsPrincipal actor, Guid id, string key) =>
        Send<OperationView>(actor, HttpMethod.Post, "/bulk-operations", new PreviewCommit(id), key: key);
    public Task<OperationView> BulkResult(ClaimsPrincipal actor, Guid id) => Get<OperationView>(actor, $"/operations/{id}");
    public Task<byte[]> Qr(ClaimsPrincipal actor, Guid id) => Get<byte[]>(actor, $"/links/{id}/qr");

    private static string Page(string path, int page, int size) => FormattableString.Invariant($"{path}?page={page}&page_size={size}");
    private Task<T> Get<T>(ClaimsPrincipal actor, string path) where T : class => Send<T>(actor, HttpMethod.Get, path);

    private string BaseUrl()
    {
        var origin = settings.Value.BackendApiBaseUrl;
        return PublicLink.ValidBase(origin) ? origin!.TrimEnd('/') : throw new InvalidOperationException("The backend API URL is not configured.");
    }

    private async Task<T> Send<T>(ClaimsPrincipal? actor, HttpMethod method, string path, object? body = null,
        long? version = null, string? key = null, CancellationToken ct = default) where T : class
    {
        var serviceKey = config["BackendAuth:AdminKey"];
        if (serviceKey is not { Length: >= 32 and <= 256 }) throw new InvalidOperationException("Admin service key is not configured.");
        var now = DateTimeOffset.UtcNow;
        // Preserve the user's authentication identity and stamp; the API independently validates both.
        var root = BaseUrl() + "/api/v1";
        string? auth = null;
        if (actor is not null)
        {
            var ticket = new AuthenticationTicket(actor, new AuthenticationProperties
                { IssuedUtc = now, ExpiresUtc = now.AddSeconds(30), AllowRefresh = false }, AuthConstants.CookieScheme);
            auth = AuthConstants.CookieName + "=" + cookies.Get(AuthConstants.CookieScheme).TicketDataFormat.Protect(ticket);
        }
        using var request = new HttpRequestMessage(method, root + path);
        request.Headers.Add(PublicTraffic.AdminServiceHeader, serviceKey);
        if (auth is not null && method != HttpMethod.Get)
        {
            using var csrf = new HttpRequestMessage(HttpMethod.Get, root + "/auth/csrf");
            csrf.Headers.Add("Cookie", auth);
            csrf.Headers.Add(PublicTraffic.AdminServiceHeader, serviceKey);
            using var proof = await http.SendAsync(csrf, ct);
            await CheckStatus(proof, ct);
            var token = await proof.Content.ReadFromJsonAsync<CsrfTokenView>(Json, ct)
                ?? throw new HttpRequestException("The API did not issue a request token.");
            if (!proof.Headers.TryGetValues("Set-Cookie", out var values))
                throw new HttpRequestException("The API did not issue a CSRF cookie.");
            var csrfCookie = SetCookieHeaderValue.ParseList(values.ToList()).SingleOrDefault(c => c.Name.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
            if (csrfCookie is null) throw new HttpRequestException("The API did not issue a CSRF cookie.");
            auth += "; " + csrfCookie.Name + "=" + csrfCookie.Value;
            request.Headers.Add("X-CSRF-Token", token.Token);
        }
        if (auth is not null) request.Headers.Add("Cookie", auth);
        if (version is not null) request.Headers.Add("If-Match", FormattableString.Invariant($"\"{version}\""));
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        using var response = await http.SendAsync(request, ct);
        await CheckStatus(response, ct);
        if (typeof(T) == typeof(object) && response.StatusCode == HttpStatusCode.NoContent) return (T)new object();
        if (typeof(T) == typeof(byte[])) return (T)(object)await response.Content.ReadAsByteArrayAsync(ct);
        return await response.Content.ReadFromJsonAsync<T>(Json, ct) ?? throw new HttpRequestException("The API response was empty.");
    }

    private static async Task CheckStatus(HttpResponseMessage response, CancellationToken ct)
    {
        if ((int)response.StatusCode >= 500)
            throw new HttpRequestException("The backend API is unavailable.", null, response.StatusCode);
        if (response.IsSuccessStatusCode) return;
        var code = "backend_request_failed";
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (problem.RootElement.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.String)
                code = value.GetString()!;
        }
        if (code == "backend_service_required") throw new HttpRequestException("The backend service credential was rejected.");
        var message = (response.StatusCode, code) switch
        {
            (HttpStatusCode.PreconditionFailed, _) => "The link changed; reload before applying changes.",
            (HttpStatusCode.Conflict, "key_already_issued") => "A key was already issued. Refresh the inventory and revoke it before issuing a replacement.",
            (HttpStatusCode.Conflict, "final_owner") => "The last usable owner cannot be removed or demoted.",
            (HttpStatusCode.BadRequest, "bucket_limit") => "Too many date buckets; choose a coarser resolution or shorter range.",
            _ => "The API could not complete this request."
        };
        throw new ApiFault((int)response.StatusCode, code, message);
    }
}
