using CrestApps.OrchardCore.DncRegistry;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What every do-not-call list that applies to the number says.
/// </summary>
public sealed class DoNotCallFact
{
    /// <summary>
    /// Gets or sets the answers, one for each list.
    /// </summary>
    public DoNotCallListAnswer[] Lists { get; set; } = [];
}
