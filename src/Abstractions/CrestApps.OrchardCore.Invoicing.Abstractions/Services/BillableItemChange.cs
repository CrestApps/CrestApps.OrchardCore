namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// What a reviewer changes on a billable item.
/// </summary>
public sealed class BillableItemChange
{
    /// <summary>
    /// Gets or sets the new quantity, or <see langword="null"/> to keep it.
    /// </summary>
    public decimal? Quantity { get; set; }

    /// <summary>
    /// Gets or sets the new price of each, or <see langword="null"/> to keep it. Changing it needs the Adjust billable
    /// rates permission, checked by the caller.
    /// </summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the new description, or <see langword="null"/> to keep it.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets why; required.
    /// </summary>
    public string Reason { get; set; }
}
