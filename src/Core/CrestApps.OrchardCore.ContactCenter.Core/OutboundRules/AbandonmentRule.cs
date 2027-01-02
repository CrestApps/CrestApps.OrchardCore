using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Holds back calls that could reach somebody before an agent is free, while too many of the campaign's answered calls
/// were abandoned. A call placed with an agent already held for it goes on, so the campaign slows down and doesn't stop.
/// </summary>
public sealed class AbandonmentRule : IOutboundRule
{
    /// <inheritdoc/>
    public string Name => "abandonment";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Abandonment;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.Abandonment,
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

        var fact = context.Facts.Get(OutboundFactKeys.Abandonment);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.Abandonment);

            yield break;
        }

        var abandonment = fact.As<AbandonmentFact>();

        yield return abandonment.IsOwnLimitReached
            ? this.Wait(context.RetryUtc, OutboundReasonCodes.AbandonmentTooHigh, abandonment.OwnLimitDetail)
            : this.Pass(abandonment.OwnLimitDetail);

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Abandonment))
        {
            var parameters = applicable.Version.GetParameters<AbandonmentParameters>();
            var percent = GetPercent(abandonment.Days, parameters, DateOnly.FromDateTime(context.NowUtc));
            var detail = percent.ToString("0.##", CultureInfo.InvariantCulture);

            yield return percent > parameters.MaximumPercent && !abandonment.AgentIsWaiting
                ? this.Wait(context.RetryUtc, OutboundReasonCodes.AbandonmentTooHigh, detail).For(applicable)
                : this.Pass(detail).For(applicable);
        }
    }

    internal static bool AppliesTo(OutboundContactRequest request)
        => string.Equals(request.Channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(request.DialerProfileId) &&
            request.Technology.IsAutomated();

    internal static double GetPercent(IEnumerable<AbandonmentDay> days, AbandonmentParameters parameters, DateOnly today)
    {
        var from = parameters.PerCalendarMonth
            ? new DateOnly(today.Year, today.Month, 1)
            : today.AddDays(1 - Math.Max(1, parameters.WindowDays));

        var counted = days.Where(day => day.Day >= from && day.Day <= today).ToArray();
        var answered = counted.Sum(day => (long)day.Answered);

        return answered == 0 ? 0 : 100d * counted.Sum(day => (long)day.Abandoned) / answered;
    }
}
