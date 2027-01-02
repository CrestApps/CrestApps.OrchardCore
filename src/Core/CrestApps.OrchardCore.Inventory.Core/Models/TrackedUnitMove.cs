using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Units of a tracked unit moved: to another location, or back to stock after they were issued.
/// </summary>
public sealed class TrackedUnitMove
{
    /// <summary>
    /// Gets or sets whether they moved between locations or came back.
    /// </summary>
    public TrackedUnitMoveKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the location they left, or <see langword="null"/> when they came back from a customer.
    /// </summary>
    public string FromLocationId { get; set; }

    /// <summary>
    /// Gets or sets the location they went to.
    /// </summary>
    public string ToLocationId { get; set; }

    /// <summary>
    /// Gets or sets the record they came back from, such as the order returned, or <see langword="null"/>.
    /// </summary>
    public RecordRef ReturnedFrom { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who moved them.
    /// </summary>
    public string ActorName { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}
