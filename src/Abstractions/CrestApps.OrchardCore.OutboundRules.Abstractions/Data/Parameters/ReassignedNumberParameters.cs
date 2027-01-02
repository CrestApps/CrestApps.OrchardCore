using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.ReassignedNumber"/>.
/// </summary>
public sealed class ReassignedNumberParameters
{
    /// <summary>
    /// Gets or sets how many days an answer counts.
    /// </summary>
    public int MaximumAnswerDays { get; set; }

    /// <summary>
    /// Gets or sets what follows when the database has nothing about the number.
    /// </summary>
    public OutboundOutcome WhenNoData { get; set; }

    /// <summary>
    /// Gets or sets what follows when the site has no account with the database.
    /// </summary>
    public OutboundOutcome WhenUnknown { get; set; }
}
