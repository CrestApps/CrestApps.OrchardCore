using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Finds and orders the checks of past decisions.
/// </summary>
public sealed class OutboundAuditIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the identifier of the check.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
