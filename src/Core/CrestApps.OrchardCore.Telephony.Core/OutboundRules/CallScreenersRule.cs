using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.Telephony.Core.OutboundRules;

/// <summary>
/// Refuses a call that a call screener of another module refuses.
/// </summary>
public sealed class CallScreenersRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "call-screeners";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Destination;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        CallScreenersFact.Key,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!AppliesTo(context.Request))
        {
            yield return this.Pass(OutboundReasonCodes.NotApplicable);

            yield break;
        }

        var fact = context.Facts.Get(CallScreenersFact.Key);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, CallScreenersFact.Key);

            yield break;
        }

        var screeners = fact.As<CallScreenersFact>();

        yield return screeners.IsAllowed
            ? this.Pass()
            : this.Refuse(OutboundReasonCodes.ScreenerRefused, screeners.Reason);
    }

    // A transfer connects somebody who is on the line already, and was never screened.
    internal static bool AppliesTo(OutboundContactRequest request)
        => string.Equals(request.Channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(request.Purpose, ConsentPurposes.ServiceTransfer, StringComparison.OrdinalIgnoreCase);
}
