namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A past decision beside the same one made again.
/// </summary>
/// <param name="Was">What was decided.</param>
/// <param name="Now">What would be decided.</param>
/// <param name="IsSame">Whether every rule gives the same answer as then.</param>
public sealed record OutboundReplay(
    OutboundAuditAnswer Was,
    OutboundAuditAnswer Now,
    bool IsSame);
