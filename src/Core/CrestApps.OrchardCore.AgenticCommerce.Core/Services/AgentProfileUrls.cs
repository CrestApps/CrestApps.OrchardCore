using CrestApps.OrchardCore.AgenticCommerce.Core.Models;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Compares the profile addresses of agent platforms. One profile can be written many ways (the host's case, a default
/// port, a fragment), so a platform is saved and looked up by the canonical form, and a variant that only differs in case,
/// query, fragment or a trailing slash is taken as the registered platform's address, never as a platform of its own.
/// </summary>
public static class AgentProfileUrls
{
    /// <summary>
    /// Returns the canonical form of a profile address: the scheme and host in lower case, no default port, no user
    /// information and no fragment; the path and the query as they are. <see langword="null"/> when it isn't an absolute
    /// http or https address.
    /// </summary>
    /// <param name="url">The address.</param>
    public static string Canonicalize(string url)
        => TryParse(url, out var uri)
            ? uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped)
            : null;

    /// <summary>
    /// Returns whether two addresses name the same profile once canonical.
    /// </summary>
    /// <param name="first">The first address.</param>
    /// <param name="second">The second address.</param>
    public static bool AreSame(string first, string second)
    {
        var canonical = Canonicalize(first);

        return canonical is not null && string.Equals(canonical, Canonicalize(second), StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns the loose form two addresses share when they differ only in case, query, fragment, a default port or a
    /// trailing slash, or <see langword="null"/>.
    /// </summary>
    /// <param name="url">The address.</param>
    public static string GetMatchKey(string url)
        => TryParse(url, out var uri)
            ? uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/').ToLowerInvariant()
            : null;

    /// <summary>
    /// Returns the platform whose profile is the address, compared canonically, or else one whose address only differs
    /// in case, query, fragment or a trailing slash, or <see langword="null"/>.
    /// </summary>
    /// <param name="platforms">The platforms.</param>
    /// <param name="url">The address.</param>
    public static AgentPlatform FindMatch(IEnumerable<AgentPlatform> platforms, string url)
    {
        ArgumentNullException.ThrowIfNull(platforms);

        var candidates = platforms.Where(platform => !string.IsNullOrEmpty(platform?.ProfileUrl)).ToList();

        return candidates.FirstOrDefault(platform => AreSame(platform.ProfileUrl, url))
            ?? (GetMatchKey(url) is { } key ? candidates.FirstOrDefault(platform => string.Equals(GetMatchKey(platform.ProfileUrl), key, StringComparison.Ordinal)) : null);
    }

    private static bool TryParse(string url, out Uri uri)
    {
        uri = null;

        return !string.IsNullOrWhiteSpace(url) &&
            Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }
}
