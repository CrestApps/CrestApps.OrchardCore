using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Commerce.Services;

/// <summary>
/// Tells the course page that a course with a price can be bought there.
/// </summary>
internal sealed class CourseSaleOfferProvider : ICourseOfferProvider
{
    /// <summary>
    /// Says whether an item is for sale. A course without a price is simply not for sale (the part's price is optional).
    /// </summary>
    /// <param name="item">The course or learning path.</param>
    /// <returns><see langword="true"/> when it has a price.</returns>
    public static bool IsForSale(ContentItem item)
        => item.TryGet<ProductPart>(out var product) && (product.Price is not null || product.PriceTiers.Count > 0);

    public Task<bool> IsOfferedAsync(ContentItem course, CancellationToken cancellationToken = default)
        => Task.FromResult(IsForSale(course));
}
