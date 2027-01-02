using CrestApps.OrchardCore.Rates.Models;

namespace CrestApps.OrchardCore.Rates.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a rate card: its bill rates, never a cost.
/// </summary>
public sealed class RateCardAuditData
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the scope kind and record.
    /// </summary>
    public string Scope { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets the default rate.
    /// </summary>
    public decimal? DefaultRate { get; set; }

    /// <summary>
    /// Gets or sets the rates.
    /// </summary>
    public IList<RateLine> Lines { get; set; } = [];
}
