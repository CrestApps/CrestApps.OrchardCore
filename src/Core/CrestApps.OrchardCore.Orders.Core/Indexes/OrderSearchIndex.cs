using YesSql.Indexes;

namespace CrestApps.OrchardCore.Orders.Core.Indexes;

/// <summary>
/// What an order is found by beside its number: a row for its customer's name and a row for each item on it.
/// </summary>
public sealed class OrderSearchIndex : MapIndex
{
    /// <summary>
    /// The most characters of a row's text. What is longer is cut.
    /// </summary>
    public const int MaxTextLength = 400;

    /// <summary>
    /// Gets or sets the identifier of the order.
    /// </summary>
    public string OrderId { get; set; }

    /// <summary>
    /// Gets or sets the customer's name, or the SKU and title of an item, upper-cased.
    /// </summary>
    public string Text { get; set; }
}
