using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Carts.Core.Services;

/// <summary>
/// The product and price a cart line has now, and why it can't be bought as it is, or <see langword="null"/> when it can.
/// </summary>
/// <param name="Problem">Why the line can't be bought.</param>
internal sealed record ResolvedLine(LocalizedString Problem)
{
    public ContentItem ContentItem { get; init; }

    public ISellableProduct Product { get; init; }

    public PriceResult Price { get; init; }

    public string Title { get; init; }

    public int MaxQuantity { get; init; } = 1;

    /// <summary>
    /// Gets the product's part, whose quantity rules the line follows.
    /// </summary>
    public ProductPart ProductPart { get; init; }

    /// <summary>
    /// Gets whether <see cref="MaxQuantity"/> is what's left in stock rather than what the price allows.
    /// </summary>
    public bool LimitedByStock { get; init; }

    public DateTime? ReleaseDateUtc { get; init; }
}
