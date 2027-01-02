using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Refuses to show a number nobody vouches for. It is the platform's own rule in every country, because a false number
/// misleads the person; the law of a place adds that the number can be called back.
/// </summary>
public sealed class CallerIdRule : IOutboundRule
{
    /// <summary>
    /// The detail of a contact that shows the carrier's default number.
    /// </summary>
    public const string CarrierDefaultDetail = "carrier-default";

    /// <summary>
    /// The detail of a contact whose number can't be looked up, because the site keeps no list of its numbers.
    /// </summary>
    public const string NoNumberListDetail = "no-number-list";

    /// <inheritdoc/>
    public string Name => "caller-id";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.CallerId;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.CallerId,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var fact = context.Facts.Get(OutboundFactKeys.CallerId);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.CallerId);

            yield break;
        }

        var callerId = fact.As<CallerIdFact>();

        if (!callerId.IsGiven)
        {
            yield return this.Pass(CarrierDefaultDetail);

            yield break;
        }

        var rules = context.GetRules(OutboundRuleFamilies.CallerId);

        if (callerId.Ownership == CallerIdOwnership.OriginalCaller)
        {
            var forbidding = rules.FirstOrDefault(rule => !rule.Version.GetParameters<CallerIdParameters>().OriginalCallerAllowed);

            yield return forbidding is null
                ? this.Pass("original-caller")
                : this.Refuse(OutboundReasonCodes.CallerIdNotOwned).For(forbidding);

            yield break;
        }

        if (callerId.Ownership == CallerIdOwnership.NotOwned)
        {
            yield return callerId.HasNumberList
                ? this.Refuse(OutboundReasonCodes.CallerIdNotOwned)
                : this.Pass(NoNumberListDetail);

            yield break;
        }

        yield return this.Pass(callerId.Ownership.ToString());

        foreach (var applicable in rules)
        {
            yield return applicable.Version.GetParameters<CallerIdParameters>().CanBeCalledBack && !callerId.CanBeCalledBack
                ? this.Refuse(OutboundReasonCodes.CallerIdMissing).For(applicable)
                : this.Pass().For(applicable);
        }
    }
}
