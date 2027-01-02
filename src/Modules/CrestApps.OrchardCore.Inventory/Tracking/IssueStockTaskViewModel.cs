namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The settings of <see cref="IssueStockTask"/>.
/// </summary>
public class IssueStockTaskViewModel
{
    public string StockItemId { get; set; }

    public string SerialNumbers { get; set; }

    public string Quantity { get; set; }

    public string AccountId { get; set; }
}
