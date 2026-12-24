using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using UrlShortener.Shared.Models;
using UrlShortener.Shared.Services;

namespace UrlShortener.Public.Services;

public sealed class PublicTrafficClient(HttpClient http, IConfiguration config, IHttpContextAccessor context)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public Task<PublicLinkMetadata?> Metadata(string path, CancellationToken ct = default) =>
        Read<PublicLinkMetadata>(HttpMethod.Get, "/metadata?path=" + Uri.EscapeDataString(path), null, ct, allowMissing: true);

    public Task<RedirectPayload?> Resolve(string path, CancellationToken ct) =>
        Read<RedirectPayload>(HttpMethod.Post, "/resolve", Traffic(path), ct, allowMissing: true);

    public async Task<ServiceResult<string>> VerifyPassword(string? path, string password, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Post, "/password", Traffic(path, password));
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            return ServiceResult<string>.Fail(429, AuthenticationAttemptLimiter.Error);
        if (response.StatusCode == HttpStatusCode.Unauthorized && await IsInvalidProof(response, ct))
            return ServiceResult<string>.Fail(401, "Invalid password or unavailable link.");
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<Admission>(Json, ct);
        if (result is not { Success: true } || !InputValidation.Destination(result.RedirectUrl))
            throw new HttpRequestException("Invalid password admission response.");
        return ServiceResult<string>.Success(result.RedirectUrl);
    }

    public async Task RecordDirectoryView(CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, "/directory-view", Traffic());
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task CheckReady(CancellationToken ct)
    {
        using var response = await http.GetAsync(BaseUrl() + "/health/ready", ct);
        response.EnsureSuccessStatusCode();
        using var request = Request(HttpMethod.Get, "/connection", null);
        using var proof = await http.SendAsync(request, ct);
        proof.EnsureSuccessStatusCode();
    }

    private async Task<T?> Read<T>(HttpMethod method, string route, PublicTraffic? data, CancellationToken ct, bool allowMissing)
        where T : class
    {
        using var request = Request(method, route, data);
        using var response = await http.SendAsync(request, ct);
        if (allowMissing && response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, ct)
            ?? throw new HttpRequestException("Public traffic response was empty.");
    }

    private HttpRequestMessage Request(HttpMethod method, string route, PublicTraffic? data)
    {
        var key = config["BackendAuth:PublicKey"];
        if (key is not { Length: >= 32 and <= 256 }) throw new InvalidOperationException("Public service key is not configured.");
        var request = new HttpRequestMessage(method, BaseUrl() + "/api/v1/public/traffic" + route);
        request.Headers.Add(PublicTraffic.ServiceHeader, key);
        if (data is not null) request.Content = JsonContent.Create(data, options: Json);
        return request;
    }

    private string BaseUrl()
    {
        var url = config["UrlShortener:BackendApiBaseUrl"];
        return PublicLink.ValidBase(url) ? url!.TrimEnd('/') : throw new InvalidOperationException("The backend API URL is not configured.");
    }

    private PublicTraffic Traffic(string? path = null, string? password = null)
    {
        var request = context.HttpContext;
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, request?.Connection.RemoteIpAddress?.ToString(),
            request?.Request.Headers.UserAgent.ToString(), path, password);
    }

    private static async Task<bool> IsInvalidProof(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.TryGetProperty("code", out var code) && code.GetString() == "invalid_link_proof";
    }

    private sealed record Admission(bool Success, string RedirectUrl);
}
