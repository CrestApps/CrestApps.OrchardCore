using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.Telephony.Core.OutboundRules;

/// <summary>
/// Refuses calls to numbers the platform never calls, whatever anybody confirmed or agreed to.
/// </summary>
public sealed class DestinationRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "destination";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Destination;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.Destination,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!string.Equals(context.Request.Channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase))
        {
            yield return this.Pass(OutboundReasonCodes.NotApplicable);

            yield break;
        }

        var fact = context.Facts.Get(OutboundFactKeys.Destination);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, fact.Problem);

            yield break;
        }

        var destination = fact.As<DestinationFact>();

        yield return destination.IsAllowed
            ? this.Pass()
            : this.Refuse(OutboundReasonCodes.DestinationNotAllowed, destination.Reason);
    }
}
