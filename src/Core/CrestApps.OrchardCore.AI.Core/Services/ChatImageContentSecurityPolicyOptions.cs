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
