using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Refuses to contact a person who said stop. A stop on one channel reaches another one where the law of the person's
/// place says so, or when the site chose it. Nothing exempts from it but a code the person needs to sign in, the
/// confirmation of the stop itself, and a colleague who is brought into a call.
/// </summary>
public sealed class OptOutRule : IOutboundRule
{
    private static readonly string[] _exemptPurposes =
    [
        ConsentPurposes.SecurityCode,
        ConsentPurposes.ComplianceReply,
        ConsentPurposes.ServiceTransfer,
    ];

    /// <inheritdoc/>
    public string Name => "opt-out";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.OptOut;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.OptOut,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_exemptPurposes.Contains(context.Request.Purpose, StringComparer.OrdinalIgnoreCase))
        {
            yield return this.Pass(OutboundReasonCodes.NotApplicable);

            yield break;
        }

        var fact = context.Facts.Get(OutboundFactKeys.OptOut);

        if (fact.State != OutboundFactState.Known)
        {
            // A source that can't say whether somebody said stop may be able to later.
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, fact.Problem);

            yield break;
        }

        var optOut = fact.As<OptOutFact>();
        var stops = optOut.Stops.Where(stop => IsForPurpose(stop, context.Request.Purpose)).ToArray();
        var own = stops.FirstOrDefault(stop => string.Equals(stop.Channel, context.Request.Channel, StringComparison.OrdinalIgnoreCase));

        if (own is not null)
        {
            yield return this.Refuse(OutboundReasonCodes.OptedOut, own.Source);

            yield break;
        }

        var other = stops.FirstOrDefault(stop => !string.Equals(stop.Channel, ConsentChannels.Email, StringComparison.OrdinalIgnoreCase));

        if (other is null)
        {
            yield return PassUnlessWaiting(optOut, context);

            yield break;
        }

        if (context.Site.StopAppliesToEveryChannel)
        {
            yield return this.Refuse(OutboundReasonCodes.OptedOut, other.Source);

            yield break;
        }

        var reaching = context
            .GetRules(OutboundRuleFamilies.Revocation)
            .FirstOrDefault(rule => rule.Version.GetParameters<RevocationParameters>().Channels.Contains(context.Request.Channel, StringComparer.OrdinalIgnoreCase));

        yield return reaching is null
            ? PassUnlessWaiting(optOut, context)
            : this.Refuse(OutboundReasonCodes.OptedOut, other.Source).For(reaching) with
            {
                Overridable = false,
            };
    }

    // A machine waits until somebody has read what the person said. An agent may call: reading it is their call to make.
    private OutboundRuleResult PassUnlessWaiting(OptOutFact fact, OutboundRuleContext context)
    {
        if (!fact.IsWaitingToBeRead)
        {
            return this.Pass();
        }

        return context.IsAutomated
            ? this.Wait(context.RetryUtc, OutboundReasonCodes.PossibleStop)
            : this.Pass(OutboundReasonCodes.PossibleStop);
    }

    private static bool IsForPurpose(OptOutEntry stop, string purpose)
        => string.IsNullOrEmpty(stop.Purpose) || string.Equals(stop.Purpose, purpose, StringComparison.OrdinalIgnoreCase);
}
