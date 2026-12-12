using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// A software license: a product and version, how many seats it gives, when it expires, the account it belongs to and
/// the assets it is installed on.
/// </summary>
public sealed class SoftwareLicense : CatalogItem
{
    /// <summary>
    /// Gets or sets the license number, such as SL-00042.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the product, such as an office suite.
    /// </summary>
    public string Product { get; set; }

    /// <summary>
    /// Gets or sets the version or edition.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or sets who publishes the product.
    /// </summary>
    public string Publisher { get; set; }

    /// <summary>
    /// Gets or sets the order or contract the license was bought under. Never the license key itself.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets how many installations it allows; 0 for no limit.
    /// </summary>
    public int Seats { get; set; }

    /// <summary>
    /// Gets or sets the last day it is valid, or <see langword="null"/> for a license that doesn't expire.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the account it belongs to, a content item id, or <see langword="null"/> for the business's own.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the assets it is installed on.
    /// </summary>
    public List<string> AssetIds { get; set; } = [];

    /// <summary>
    /// Gets or sets notes about it.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the expiry date a notice was sent for, so each expiry date is noticed once.
    /// </summary>
    public DateOnly? ExpiryNoticeSentFor { get; set; }

    /// <summary>
    /// Gets or sets when it was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
