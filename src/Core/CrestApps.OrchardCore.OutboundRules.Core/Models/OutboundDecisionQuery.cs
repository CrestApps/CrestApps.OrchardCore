using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Chooses decisions. An empty value doesn't limit them.
/// </summary>
public sealed class OutboundDecisionQuery
{
    /// <summary>
    /// Gets or sets the number, in E.164 form.
    /// </summary>
    public string Destination { get; set; }

    /// <summary>
    /// Gets or sets the outcome.
    /// </summary>
    public OutboundOutcome? Outcome { get; set; }

    /// <summary>
    /// Gets or sets the source's key.
    /// </summary>
    public string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only refusals that a person set aside are chosen.
    /// </summary>
    public bool OnlyOverridden { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only contacts that missed something they had to do are chosen.
    /// </summary>
    public bool OnlyMissedObligations { get; set; }

    /// <summary>
    /// Gets or sets the first moment.
    /// </summary>
    public DateTime? FromUtc { get; set; }

    /// <summary>
    /// Gets or sets how many to pass over.
    /// </summary>
    public int Skip { get; set; }

    /// <summary>
    /// Gets or sets how many to return.
    /// </summary>
    public int Take { get; set; }
}
