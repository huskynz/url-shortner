namespace UrlShortener.Shared.Models;

// Only data already displayed in the public directory. Never serialize the URL entity.
public sealed record PublicDirectoryEntry(string ShortPath, string RedirectUrl, bool Deprecated);
