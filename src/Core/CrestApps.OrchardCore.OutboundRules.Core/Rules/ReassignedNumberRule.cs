using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Refuses a number that went to somebody else after the person agreed.
/// </summary>
public sealed class ReassignedNumberRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "reassigned-number";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.ReassignedNumber;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.ReassignedNumber,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var fact = context.Facts.Get(OutboundFactKeys.ReassignedNumber);

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.ReassignedNumber))
        {
            yield return Judge(context, fact, applicable.Version.GetParameters<ReassignedNumberParameters>()).For(applicable);
        }
    }

    private OutboundRuleResult Judge(OutboundRuleContext context, OutboundFact fact, ReassignedNumberParameters parameters)
    {
        if (fact.State == OutboundFactState.Unavailable)
        {
            return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.ReassignedNumber);
        }

        if (fact.State == OutboundFactState.Unknown)
        {
            return Follow(context, parameters.WhenUnknown, OutboundReasonCodes.EvidenceUnavailable, "no-account");
        }

        var answer = fact.As<ReassignedNumberFact>();

        if (context.NowUtc - answer.AskedUtc > TimeSpan.FromDays(parameters.MaximumAnswerDays))
        {
            return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.ReassignedNumber);
        }

        return answer.Answer switch
        {
            ReassignedNumberAnswer.No => this.Pass(),
            ReassignedNumberAnswer.NoData => Follow(context, parameters.WhenNoData, OutboundReasonCodes.EvidenceUnavailable, "no-data"),
            _ => this.Refuse(OutboundReasonCodes.NumberReassigned),
        };
    }

    private OutboundRuleResult Follow(OutboundRuleContext context, OutboundOutcome outcome, string reason, string detail)
        => outcome switch
        {
            OutboundOutcome.Allowed => this.Pass(detail),
            OutboundOutcome.NotBefore => this.Wait(context.RetryUtc, reason, detail),
            _ => this.Refuse(reason, detail),
        };
}
