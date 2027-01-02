namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What pricing a purchase order's lines did.
/// </summary>
/// <param name="Priced">How many lines took a price.</param>
/// <param name="LeadTimeDays">The longest lead time of the lines looked at, or <see langword="null"/>.</param>
public sealed record SupplierPricingResult(int Priced, int? LeadTimeDays)
{
    /// <summary>
    /// Nothing was priced.
    /// </summary>
    public static readonly SupplierPricingResult None = new(0, null);
}
