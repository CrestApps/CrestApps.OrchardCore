using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Keeps an asset a software license is installed on from being deleted.
/// </summary>
public sealed class SoftwareLicenseAssetUsage : IAssetUsage
{
    private readonly SoftwareLicenseStore _licenses;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseAssetUsage"/> class.
    /// </summary>
    /// <param name="licenses">The license store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseAssetUsage(SoftwareLicenseStore licenses, IStringLocalizer<SoftwareLicenseAssetUsage> stringLocalizer)
    {
        _licenses = licenses;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> GetUsageAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);

        var licenses = await _licenses.ListByAssetAsync(asset.ItemId, cancellationToken);

        return licenses.Count == 0 ? null : S["Software licenses are installed on it: {0}.", string.Join(", ", licenses.Select(license => license.Number))];
    }
}
