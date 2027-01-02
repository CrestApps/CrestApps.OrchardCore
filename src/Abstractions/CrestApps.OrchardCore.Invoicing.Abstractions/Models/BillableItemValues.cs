namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// What a reviewer sees and changes of a billable item, before or after an adjustment.
/// </summary>
public sealed class BillableItemValues
{
    /// <summary>
    /// Gets or sets the quantity.
    /// </summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Gets or sets the price of each.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the review state.
    /// </summary>
    public BillableReviewState State { get; set; }

    /// <summary>
    /// Takes the values of an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>Its values.</returns>
    public static BillableItemValues Of(BillableItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new BillableItemValues
        {
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice,
            Description = item.Description,
            State = item.EffectiveReviewState,
        };
    }
}
