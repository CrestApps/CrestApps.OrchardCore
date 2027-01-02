using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Every leg to a telephone number was allowed by a decision of the outbound rules, made before it, for that number, and for that one leg.
/// </summary>
public sealed class EveryLegHasItsDecision : ICallInvariant
{
    private readonly Dictionary<string, string> _used = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public string Id => "I1";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (var leg in view.NewLegs.Where(leg => leg.Kind is LegKind.Customer or LegKind.Transfer))
        {
            if (leg.DecisionId is null)
            {
                yield return $"{leg.Id} was placed without a decision.";

                continue;
            }

            var decision = view.Decisions.FirstOrDefault(item => item.ItemId == leg.DecisionId);

            if (decision is null)
            {
                yield return $"{leg.Id} names a decision that is not stored.";
            }
            else if (decision.Outcome != OutboundOutcome.Allowed)
            {
                yield return $"{leg.Id} was placed although its decision says {decision.Outcome}.";
            }
            else if (decision.Request.Destination.Value != leg.Party)
            {
                yield return $"{leg.Id} goes to another number than its decision is about.";
            }
            else if (decision.DecidedUtc > leg.CreatedUtc)
            {
                yield return $"{leg.Id} was placed before its decision was made.";
            }

            if (!_used.TryAdd($"{leg.DecisionId}/{leg.Kind}", leg.Id))
            {
                yield return $"{leg.Id} uses the decision {_used[$"{leg.DecisionId}/{leg.Kind}"]} was placed with.";
            }
        }
    }
}
