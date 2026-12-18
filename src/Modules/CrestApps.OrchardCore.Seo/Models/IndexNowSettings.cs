using System.Security.Cryptography;

namespace CrestApps.OrchardCore.Seo.Models;

/// <summary>
/// The site's IndexNow settings: whether the URLs of pages that are published, changed or removed are sent to the
/// search engines that share IndexNow (Bing, Yandex, Naver, Seznam and others; Google does not take part).
/// </summary>
public sealed class IndexNowSettings
{
    /// <summary>
    /// The endpoint every IndexNow search engine shares.
    /// </summary>
    public const string DefaultEndpoint = "https://api.indexnow.org/indexnow";

    /// <summary>
    /// The endpoints offered in the settings.
    /// </summary>
    public static readonly IReadOnlyList<string> KnownEndpoints =
    [
        DefaultEndpoint,
        "https://www.bing.com/indexnow",
        "https://yandex.com/indexnow",
        "https://searchadvisor.naver.com/indexnow",
        "https://search.seznam.cz/indexnow",
    ];

    /// <summary>
    /// Gets or sets a value indicating whether URLs are sent.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the key that proves the site owns its URLs. It is public by design: the site serves it at
    /// <c>/{key}.txt</c>.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the endpoint the URLs are sent to.
    /// </summary>
    public string Endpoint { get; set; } = DefaultEndpoint;

    /// <summary>
    /// Says whether a key has the form IndexNow accepts: 8 to 128 letters, digits and dashes.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the key is valid.</returns>
    public static bool IsValidKey(string key)
        => key is { Length: >= 8 and <= 128 } && key.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    /// <summary>
    /// Says whether an endpoint can be used: one of <see cref="KnownEndpoints"/> or another HTTPS URL.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns><see langword="true"/> when the endpoint is valid.</returns>
    public static bool IsValidEndpoint(string endpoint)
        => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.Query);

    /// <summary>
    /// Makes a new key.
    /// </summary>
    /// <returns>A key of 32 lowercase hexadecimal characters.</returns>
    public static string NewKey()
        => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
