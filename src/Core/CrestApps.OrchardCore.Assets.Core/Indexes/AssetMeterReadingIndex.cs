using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Indexes meter readings by asset, meter and time.
/// </summary>
public sealed class AssetMeterReadingIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets the meter.
    /// </summary>
    public string Meter { get; set; }

    /// <summary>
    /// Gets or sets when it was read.
    /// </summary>
    public DateTime Utc { get; set; }
}
