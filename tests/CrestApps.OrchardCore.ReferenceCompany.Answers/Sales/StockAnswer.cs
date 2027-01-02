namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What is right about the stock of one product.
/// </summary>
/// <param name="Product">The product's key in the tables.</param>
/// <param name="OnHand">The units in the building, in both locations.</param>
/// <param name="Held">The units an open checkout holds.</param>
/// <param name="Threshold">The number at or below which the product is low.</param>
/// <param name="OnOrder">The units a purchase order that was sent still has to bring.</param>
public sealed record StockAnswer(string Product, int OnHand, int Held, int Threshold, int OnOrder)
{
    /// <summary>
    /// Gets the units that can be sold.
    /// </summary>
    public int Available => OnHand - Held;

    /// <summary>
    /// Gets a value indicating whether the product is low: at its threshold counts.
    /// </summary>
    public bool IsLow => Available <= Threshold;
}
