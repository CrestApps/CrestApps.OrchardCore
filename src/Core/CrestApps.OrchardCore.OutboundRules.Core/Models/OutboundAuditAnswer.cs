using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// What a past decision said, or would say when it is made again.
/// </summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="ReasonCode">Why, or nothing when it was allowed.</param>
/// <param name="RuleId">The rule that decided, or nothing when it was allowed.</param>
/// <param name="Family">The kind of that rule.</param>
/// <param name="Jurisdiction">The place of that rule.</param>
public sealed record OutboundAuditAnswer(
    OutboundOutcome Outcome,
    string ReasonCode = null,
    string RuleId = null,
    string Family = null,
    string Jurisdiction = null)
{
    /// <summary>
    /// Takes the answer out of a decision.
    /// </summary>
    /// <param name="decision">The decision.</param>
    public static OutboundAuditAnswer From(OutboundDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);

        return decision.IsAllowed
            ? new OutboundAuditAnswer(OutboundOutcome.Allowed)
            : new OutboundAuditAnswer(
                decision.Outcome,
                decision.ReasonCode,
                decision.DecidingResult?.RuleId,
                decision.DecidingResult?.Family,
                decision.DecidingResult?.Jurisdiction);
    }
}
