using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Asks for the consent a purpose and a technology need at the person's place. The result names the consent it relied
/// on, or what is missing.
/// </summary>
public sealed class ConsentRequiredRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "consent";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Consent;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.ConsentGrants,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var fact = context.Facts.Get(OutboundFactKeys.ConsentGrants);

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Consent))
        {
            if (fact.State == OutboundFactState.Unavailable)
            {
                yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.ConsentGrants).For(applicable);

                continue;
            }

            var (reason, grant) = ConsentMatcher.Find(
                fact.As<ConsentGrantsFact>()?.Grants ?? [],
                context.Request,
                applicable.Version.GetParameters<ConsentParameters>(),
                context.NowUtc);

            yield return reason == OutboundReasonCodes.Passed
                ? this.Pass(grant.GrantId).For(applicable)
                : this.Refuse(reason, grant?.GrantId).For(applicable);
        }
    }
}
