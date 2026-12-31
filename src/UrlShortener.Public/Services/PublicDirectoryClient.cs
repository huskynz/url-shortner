using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using UrlShortener.Shared.Models;
using UrlShortener.Shared.Options;
using UrlShortener.Shared.Services;

namespace UrlShortener.Public.Services;

public sealed class PublicDirectoryClient(HttpClient http, IOptions<UrlShortenerOptions> options, IConfiguration config)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<PageResult<PublicDirectoryEntry>> ListAsync(int page, int size, string search, string status,
        string sort, bool descending, CancellationToken ct = default)
    {
        var origin = options.Value.BackendApiBaseUrl;
        if (!PublicLink.ValidBase(origin)) throw new InvalidOperationException("The backend API URL is not configured.");

        var url = QueryHelpers.AddQueryString(origin!.TrimEnd('/') + "/api/v1/public/directory", new Dictionary<string, string?>
        {
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
            ["page_size"] = size.ToString(CultureInfo.InvariantCulture),
            ["search"] = string.IsNullOrWhiteSpace(search) ? null : search,
            ["status"] = status,
            ["sort"] = sort,
            ["descending"] = descending ? "true" : "false"
        });
        var key = config["BackendAuth:PublicKey"];
        if (key is not { Length: >= 32 and <= 256 }) throw new InvalidOperationException("Public service key is not configured.");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(PublicTraffic.ServiceHeader, key);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PageResult<PublicDirectoryEntry>>(Json, ct)
            ?? throw new HttpRequestException("The public directory response was empty.");
    }
}
