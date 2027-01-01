namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// One line of the list of what to order.
/// </summary>
/// <param name="Product">The product's key in the tables.</param>
/// <param name="Supplier">The supplier's key.</param>
/// <param name="Quantity">The units to order, in full packs and at least the supplier's minimum.</param>
/// <param name="UnitCost">The cost of a unit.</param>
/// <param name="Currency">The currency the supplier is paid in.</param>
public sealed record ReorderAnswer(string Product, string Supplier, int Quantity, decimal UnitCost, string Currency)
{
    /// <summary>
    /// Gets the cost of the line.
    /// </summary>
    public decimal Cost => Quantity * UnitCost;
}
