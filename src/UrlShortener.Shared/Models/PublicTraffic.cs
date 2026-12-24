namespace UrlShortener.Shared.Models;

public sealed record PublicTraffic(Guid Id, DateTimeOffset SentAt, string? IpAddress, string? UserAgent,
    string? Path = null, string? Password = null)
{
    public const string ServiceHeader = "X-Public-Service-Key";
    public const string AdminServiceHeader = "X-Admin-Service-Key";
    public const string Actor = "public-traffic-v1";
}

public sealed record PublicLinkMetadata(bool Private, bool Deprecated);
