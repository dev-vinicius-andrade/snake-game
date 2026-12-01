namespace Library.Commons.Api.Cors;

/// <summary>
/// Whether a browser origin (<c>scheme://host[:port]</c>) fits one of the configured patterns. A pattern is an origin, and its host may
/// start with <c>*.</c> for any sub-domain at any depth: <c>https://*.itch.zone</c> lets in <c>https://html-classic.itch.zone</c> but not
/// <c>https://itch.zone</c>. A pattern without a scheme is https. <c>*</c> alone, a wildcard on a top-level domain (<c>*.zone</c>) or a
/// wildcard anywhere else lets in nothing: "any origin" is never a pattern.
/// </summary>
public static class OriginPatterns
{
    public static bool Matches(string? origin, IEnumerable<string>? patterns)
        => patterns is not null && patterns.Any(pattern => Matches(origin, pattern));

    public static bool Matches(string? origin, string? pattern)
    {
        if (!TryParseOrigin(origin, out var scheme, out var host, out var port)) return false;
        if (!TryParsePattern(pattern, out var patternScheme, out var patternHost, out var patternPort)) return false;
        if (scheme != patternScheme || port != patternPort) return false;
        if (!patternHost.StartsWith("*.", StringComparison.Ordinal)) return host == patternHost;
        var suffix = patternHost[1..]; // ".itch.zone"
        return host.Length > suffix.Length && host.EndsWith(suffix, StringComparison.Ordinal);
    }

    private static bool TryParseOrigin(string? origin, out string scheme, out string host, out int port)
    {
        scheme = host = string.Empty;
        port = 0;
        if (!Uri.TryCreate(origin?.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) return false;
        if (uri.AbsolutePath != "/" || uri.Query != string.Empty || uri.Fragment != string.Empty || uri.UserInfo != string.Empty) return false;
        scheme = uri.Scheme;
        host = uri.IdnHost.ToLowerInvariant();
        port = uri.Port;
        return true;
    }

    private static bool TryParsePattern(string? pattern, out string scheme, out string host, out int port)
    {
        scheme = host = string.Empty;
        port = 0;
        var text = pattern?.Trim().TrimEnd('/').ToLowerInvariant();
        if (string.IsNullOrEmpty(text)) return false;
        if (!text.Contains("://", StringComparison.Ordinal)) text = $"https://{text}";

        var wildcard = text.Contains("://*.", StringComparison.Ordinal);
        // Uri does not take a '*' in a host: parse the pattern with a placeholder label in its place.
        var parsable = wildcard ? text.Replace("://*.", "://wildcard.", StringComparison.Ordinal) : text;
        if (parsable.Contains('*')) return false;
        if (!TryParseOrigin(parsable, out scheme, out host, out port)) return false;
        if (!wildcard) return true;

        var suffix = host["wildcard.".Length..];
        // A wildcard needs at least a name and its top-level domain under it: *.itch.zone, not *.zone.
        if (!suffix.Contains('.')) return false;
        host = $"*.{suffix}";
        return true;
    }
}
