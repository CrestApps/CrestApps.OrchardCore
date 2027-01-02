namespace CrestApps.OrchardCore.Products.Jobs;

/// <summary>
/// How far <see cref="ProductSaleScheduleJob"/> got. A tenant has one.
/// </summary>
public sealed class ProductSaleScheduleState
{
    /// <summary>
    /// Gets or sets the time up to which the sales that started or ended are in the listings.
    /// </summary>
    public DateTime CheckedUntilUtc { get; set; }
}
