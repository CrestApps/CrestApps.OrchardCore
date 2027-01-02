using CrestApps.OrchardCore.Assets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Assets.ViewModels;

/// <summary>
/// An asset's page.
/// </summary>
public class AssetDetailsViewModel
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    [BindNever]
    public Asset Asset { get; set; }

    /// <summary>
    /// Gets or sets what other modules show about the asset: the DetailAdmin display of their drivers of
    /// <see cref="Asset"/>, rendered under the asset's own cards.
    /// </summary>
    [BindNever]
    public IShape Sections { get; set; }

    /// <summary>
    /// Gets or sets its type.
    /// </summary>
    [BindNever]
    public AssetType Type { get; set; }

    /// <summary>
    /// Gets or sets the assets it is inside, from the top down.
    /// </summary>
    [BindNever]
    public IReadOnlyList<Asset> Ancestors { get; set; } = [];

    /// <summary>
    /// Gets or sets the assets inside it.
    /// </summary>
    [BindNever]
    public IReadOnlyList<Asset> Children { get; set; } = [];

    /// <summary>
    /// Gets or sets its meter readings, newest first.
    /// </summary>
    [BindNever]
    public IReadOnlyList<AssetMeterReading> Readings { get; set; } = [];

    /// <summary>
    /// Gets or sets today.
    /// </summary>
    [BindNever]
    public DateOnly Today { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user can change it.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets the name of the customer, company or contact that owns it.
    /// </summary>
    [BindNever]
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets the meter of a new reading.
    /// </summary>
    public string Meter { get; set; }

    /// <summary>
    /// Gets or sets the value of a new reading.
    /// </summary>
    public decimal? Value { get; set; }
}
