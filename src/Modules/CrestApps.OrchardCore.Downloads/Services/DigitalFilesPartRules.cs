namespace CrestApps.OrchardCore.Downloads.Services;

/// <summary>
/// The rules of a product's download limits, shared by the Digital Files part's editor
/// (<c>DigitalFilesPartDisplayDriver</c>) and <c>setProductDownloadLimits</c>. For both values, none means the site's
/// setting and zero means no limit.
/// </summary>
internal static class DigitalFilesPartRules
{
    /// <summary>
    /// The most downloads of a file a product may allow.
    /// </summary>
    public const int MaxDownloadLimit = 10_000;

    /// <summary>
    /// The most days a buyer's links may work.
    /// </summary>
    public const int MaxLinkLifetimeDays = 3650;

    /// <summary>
    /// Gets whether a download limit is allowed: none, or from 0 (no limit) to <see cref="MaxDownloadLimit"/>.
    /// </summary>
    /// <param name="value">The limit.</param>
    public static bool IsDownloadLimit(int? value)
        => value is null or (>= 0 and <= MaxDownloadLimit);

    /// <summary>
    /// Gets whether a link lifetime is allowed: none, or from 0 (never expires) to <see cref="MaxLinkLifetimeDays"/>.
    /// </summary>
    /// <param name="value">The number of days.</param>
    public static bool IsLinkLifetimeDays(int? value)
        => value is null or (>= 0 and <= MaxLinkLifetimeDays);
}
