using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Units of a tracked unit issued: what for, to whom and when.
/// </summary>
public sealed class TrackedUnitIssue
{
    /// <summary>
    /// Gets or sets the record the units were issued for, such as a purchase requisition or a ticket.
    /// </summary>
    public RecordRef IssuedFor { get; set; }

    /// <summary>
    /// Gets or sets the line of that record, such as the order line sold, or <see langword="null"/>.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets the customer account they went to, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the user id of the customer they went to when there's no account, such as the buyer of an order,
    /// or <see langword="null"/>.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the location they left.
    /// </summary>
    public string LocationId { get; set; }

    /// <summary>
    /// Gets or sets how many of them came back to stock since.
    /// </summary>
    public int Returned { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who issued them.
    /// </summary>
    public string ActorName { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}
