using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The image and media sources a page that renders AI chat may load, set under
/// <c>CrestApps_AI:Chat:ContentSecurityPolicy</c>.
/// </summary>
public sealed class ChatImageContentSecurityPolicyOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "CrestApps_AI:Chat:ContentSecurityPolicy";

    /// <summary>
    /// Gets or sets a value indicating whether pages that render chat send the policy. Defaults to <see langword="false"/>:
    /// the policy covers the whole page, so it also blocks what the site doesn't list, such as map tiles and external
    /// avatars on a page that carries a chat widget.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets the image and media sources allowed besides the site itself, <c>data:</c> and <c>blob:</c>, such as a map
    /// tile server or an AI provider's image host: <c>https://tile.openstreetmap.org</c>. The hosts named here are also
    /// the ones whose images the chat shows in an answer, whether or not the policy is sent.
    /// </summary>
    public List<string> ImageSources { get; } = [];

    /// <summary>
    /// Gets or sets the media CDN address of the tenant (<c>OrchardCore_Media:CdnBaseUrl</c>). Its origin is allowed
    /// without being listed in <see cref="ImageSources"/>.
    /// </summary>
    public string MediaCdnBaseUrl { get; set; }
}

/// <summary>
/// Sends a <c>Content-Security-Policy</c> that limits where images, audio and video may load from on a page that renders
/// AI chat, when a site turns it on. The chat renders model output as Markdown, so a poisoned page or document could have
/// the model write an image whose URL carries the conversation, which the browser would fetch without a click. The chat
/// scripts' own sanitizer already drops audio, video, SVG, style and the attributes that load images, and shows only the
/// images of the site and of <see cref="AllowedImageHosts"/>; the header is the browser's own check behind it. It is added
/// beside any policy the site already sends; browsers enforce every policy, so it only narrows images and media.
/// </summary>
/// <remarks>
/// <see cref="ChatImageContentSecurityPolicyShapeEvents"/> sends it when a shape that renders chat is displayed, a cached
/// one included, so the page that carries it gets the header.
/// </remarks>
public sealed partial class ChatImageContentSecurityPolicy
{
    private const string AppliedKey = "CrestApps.AI.ChatImageContentSecurityPolicy";

    private readonly ChatImageContentSecurityPolicyOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatImageContentSecurityPolicy"/> class.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    public ChatImageContentSecurityPolicy(
        IOptions<ChatImageContentSecurityPolicyOptions> options,
        ILogger<ChatImageContentSecurityPolicy> logger)
    {
        _options = options.Value;
        _logger = logger;

        var sources = new List<string> { "'self'", "data:", "blob:" };
        var hosts = new List<string>();

        foreach (var source in _options.ImageSources)
        {
            // A source holds no separator, so configuration can't add another directive.
            if (string.IsNullOrWhiteSpace(source) || source.IndexOfAny([';', ',', '\'', '"', '\r', '\n']) >= 0)
            {
                continue;
            }

            sources.Add(source.Trim());

            if (ToHost(source) is { } host)
            {
                hosts.Add(host);
            }
        }

        // The tenant's media CDN serves its own media, generated images included, so its origin is allowed without being
        // listed.
        if (Uri.TryCreate(_options.MediaCdnBaseUrl?.Trim(), UriKind.Absolute, out var cdn) && cdn.Scheme is "https" or "http")
        {
            sources.Add(cdn.GetLeftPart(UriPartial.Authority));
            hosts.Add(cdn.Authority.ToLowerInvariant());
        }

        var list = string.Join(' ', sources.Distinct(StringComparer.OrdinalIgnoreCase));

        // Audio and video load cross-origin without a click as well, and img-src does not cover them.
        Policy = $"img-src {list}; media-src {list}";
        AllowedImageHosts = hosts.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>
    /// Gets a value indicating whether the site sends the policy.
    /// </summary>
    public bool IsEnabled => _options.Enabled;

    /// <summary>
    /// Gets the policy the header carries.
    /// </summary>
    public string Policy { get; }

    /// <summary>
    /// Gets the hosts, besides the site itself, whose images the chat shows in an answer: the hosts of
    /// <see cref="ChatImageContentSecurityPolicyOptions.ImageSources"/> and of the media CDN, as the chat scripts'
    /// <c>allowedImageHosts</c> expects them (<c>host</c>, <c>host:port</c> or <c>*.host</c>). An image from any other host
    /// is shown as a link.
    /// </summary>
    public IReadOnlyList<string> AllowedImageHosts { get; }

    /// <summary>
    /// Adds the policy to the response, once, unless the policy is turned off. A response that has already started can't
    /// take a header any more, which is logged.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public void Apply(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (!_options.Enabled || httpContext.Items.ContainsKey(AppliedKey))
        {
            return;
        }

        httpContext.Items[AppliedKey] = true;

        if (httpContext.Response.HasStarted)
        {
            _logger.LogWarning("A page that renders AI chat was sent without its image Content-Security-Policy: the response had already started when the chat was rendered.");

            return;
        }

        httpContext.Response.Headers.Append("Content-Security-Policy", Policy);
    }

    // The host a source names, as the chat scripts match it: an http or https source, or a host source without a scheme.
    // A scheme source (https:, data:), a keyword or * names no host.
    private static string ToHost(string source)
    {
        var value = source.Trim();
        var schemeEnd = value.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd >= 0)
        {
            var scheme = value[..schemeEnd];

            if (!scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && !scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            value = value[(schemeEnd + 3)..];
        }

        var pathStart = value.IndexOfAny(['/', '?', '#']);

        if (pathStart >= 0)
        {
            value = value[..pathStart];
        }

        return HostPattern().IsMatch(value) ? value.ToLowerInvariant() : null;
    }

    [GeneratedRegex(@"^(?:\*\.)?[a-z0-9-]+(?:\.[a-z0-9-]+)*(?::\d{1,5})?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HostPattern();
}
