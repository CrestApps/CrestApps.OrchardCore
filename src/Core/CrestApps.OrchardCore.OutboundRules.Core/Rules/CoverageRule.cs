using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Refuses what can't be judged: a contact without a number, to a place nobody knows, to a place whose rules nobody
/// researched, or under rules whose review is missing or ran out. What a person asked for, and what they need to sign
/// in, goes on; so does a call somebody dials by hand, which follows the values there are.
/// </summary>
public sealed class CoverageRule : IOutboundRule
{
    private static readonly string[] _purposesWithoutPlace =
    [
        ConsentPurposes.Transactional,
        ConsentPurposes.ConversationReply,
        ConsentPurposes.SecurityCode,
        ConsentPurposes.ServiceTransfer,
        ConsentPurposes.ComplianceReply,
    ];

    /// <inheritdoc/>
    public string Name => "coverage";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Coverage;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.Location,
        OutboundFactKeys.SiteRules,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.Request.Destination.HasValue)
        {
            yield return this.Refuse(OutboundReasonCodes.NoDestination);

            yield break;
        }

        // The settings hold stricter values and confirmations: without them nothing can be said.
        if (context.Facts.Get(OutboundFactKeys.SiteRules).State == OutboundFactState.Unavailable)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.SiteRules);

            yield break;
        }

        var needsPlace = !_purposesWithoutPlace.Contains(context.Request.Purpose, StringComparer.OrdinalIgnoreCase);

        foreach (var result in JudgePlaces(context, needsPlace))
        {
            yield return result;
        }

        foreach (var result in JudgeReviews(context))
        {
            yield return result;
        }
    }

    private IEnumerable<OutboundRuleResult> JudgePlaces(OutboundRuleContext context, bool needsPlace)
    {
        var location = context.Facts.Get(OutboundFactKeys.Location);

        if (!needsPlace)
        {
            yield return this.Pass();

            yield break;
        }

        if (location.State == OutboundFactState.Unavailable)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.Location);

            yield break;
        }

        if ((context.Location?.Places.Length ?? 0) == 0)
        {
            // A person can know where somebody is when the platform doesn't.
            yield return this.Refuse(OutboundReasonCodes.PlaceUnknown) with
            {
                Overridable = !context.IsAutomated,
            };

            yield break;
        }

        foreach (var code in context.Places.Select(place => place.Jurisdiction).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var country = context.RuleSet.GetJurisdiction(OutboundRuleSet.GetCountry(code));
            var jurisdiction = context.RuleSet.GetJurisdiction(code);

            var reason = country is null
                ? OutboundReasonCodes.CountryNotCovered
                : jurisdiction is null || jurisdiction.Coverage == OutboundJurisdictionCoverage.NotResearched
                    ? OutboundReasonCodes.PlaceNotResearched
                    : null;

            var result = reason is null || !context.IsAutomated || !context.IsMarketing
                ? this.Pass(reason)
                : this.Refuse(reason);

            yield return result with
            {
                Jurisdiction = code,
            };
        }

        // The places of a country nobody has data for have no time zones in the rule set, and so none above.
        foreach (var evidence in context.Location.Places.Where(evidence => context.Places.All(place => !string.Equals(place.Jurisdiction, evidence.Jurisdiction, StringComparison.OrdinalIgnoreCase))))
        {
            var result = context.IsAutomated && context.IsMarketing
                ? this.Refuse(OutboundReasonCodes.CountryNotCovered)
                : this.Pass(OutboundReasonCodes.CountryNotCovered);

            yield return result with
            {
                Jurisdiction = evidence.Jurisdiction,
            };
        }
    }

    private IEnumerable<OutboundRuleResult> JudgeReviews(OutboundRuleContext context)
    {
        if (!context.IsAutomated)
        {
            yield break;
        }

        foreach (var applicable in context.GetAllRules())
        {
            var day = applicable.Places.Max(place => context.GetDay(place.TimeZoneId));
            var (status, _) = OutboundReviewStates.Get(applicable.Definition, context.Site, day);
            var reason = GetReason(status, context);

            if (reason is not null)
            {
                yield return this.Refuse(reason, applicable.Definition.Id).For(applicable) with
                {
                    Overridable = false,
                };
            }
        }

        // "This state has no rules of its own" is a finding too, and somebody has to have agreed with it.
        foreach (var place in context.Places.DistinctBy(place => place.Jurisdiction, StringComparer.OrdinalIgnoreCase))
        {
            var jurisdiction = context.RuleSet.GetJurisdiction(place.Jurisdiction);

            if (jurisdiction is not { Coverage: OutboundJurisdictionCoverage.CountryOnly })
            {
                continue;
            }

            var (status, _) = OutboundReviewStates.Get(jurisdiction, context.Site, context.GetDay(place.TimeZoneId));
            var reason = GetReason(status, context);

            if (reason is not null)
            {
                yield return this.Refuse(reason, OutboundReviewStates.GetId(jurisdiction)) with
                {
                    Jurisdiction = jurisdiction.Code,
                    Overridable = false,
                };
            }
        }
    }

    private static string GetReason(OutboundReviewStatus status, OutboundRuleContext context)
        => status switch
        {
            OutboundReviewStatus.Expired => OutboundReasonCodes.RuleExpired,
            OutboundReviewStatus.Unreviewed when context.IsMarketing => OutboundReasonCodes.RulesNotReviewed,
            _ => null,
        };
}
