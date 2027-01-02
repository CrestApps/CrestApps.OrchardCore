using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// What a unit of distance is paid at, from a day on (plan M14 E), such as 0.70 a mile from 1 January.
/// </summary>
public sealed class MileageRate : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name, such as Standard rate 2026.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the first day the rate is paid.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets what a unit is paid, in <see cref="Currency"/>.
    /// </summary>
    public decimal RatePerUnit { get; set; }

    /// <summary>
    /// Gets or sets the unit: <c>km</c> or <c>mi</c>.
    /// </summary>
    public string Unit { get; set; } = "km";

    /// <summary>
    /// Gets or sets the currency of the rate.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who created it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who created it.
    /// </summary>
    public string Author { get; set; }
}
