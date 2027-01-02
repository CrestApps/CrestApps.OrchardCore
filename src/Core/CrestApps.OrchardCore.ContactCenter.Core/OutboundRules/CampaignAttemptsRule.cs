using System.Globalization;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Keeps the campaign's own limits: the attempts per record, the pause between two attempts, and no call to a number
/// that is not in service.
/// </summary>
public sealed class CampaignAttemptsRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "campaign-attempts";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Campaign;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.CampaignAttempts,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!CampaignRules.AppliesTo(context.Request))
        {
            yield return this.Pass(OutboundReasonCodes.NotApplicable);

            yield break;
        }

        var fact = context.Facts.Get(OutboundFactKeys.CampaignAttempts);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.CampaignAttempts);

            yield break;
        }

        var attempts = fact.As<CampaignAttemptsFact>();

        // A number already found dead is not dialed again, whatever else would allow it: the answer cannot change.
        if (attempts.IsNotInService)
        {
            yield return this.Refuse(OutboundReasonCodes.NumberNotInService);
        }

        if (attempts.Maximum is int maximum && attempts.Made >= maximum)
        {
            yield return this.Refuse(OutboundReasonCodes.CampaignAttemptsUsed, maximum.ToString(CultureInfo.InvariantCulture));
        }

        if (attempts.PauseEndsUtc is DateTime pauseEndsUtc && pauseEndsUtc > context.NowUtc)
        {
            yield return this.Wait(pauseEndsUtc, OutboundReasonCodes.CampaignPause);
        }

        yield return this.Pass();
    }
}
