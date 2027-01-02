using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Makes a past decision again from the evidence it was made with. It reads nothing else, so the answer only depends on
/// the rules it is given.
/// </summary>
public sealed class OutboundReplayer
{
    private readonly OutboundRuleEvaluator _evaluator;
    private readonly OutboundRulesOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundReplayer"/> class.
    /// </summary>
    /// <param name="evaluator">What asks every rule.</param>
    /// <param name="options">How long a contact waits for evidence that couldn't be read.</param>
    public OutboundReplayer(
        OutboundRuleEvaluator evaluator,
        IOptions<OutboundRulesOptions> options)
    {
        _evaluator = evaluator;
        _options = options.Value;
    }

    /// <summary>
    /// Makes a decision again.
    /// </summary>
    /// <param name="record">The decision.</param>
    /// <param name="ruleSet">The rules to ask.</param>
    /// <param name="reviews">The reviews of those rules, or nothing for the ones of that time.</param>
    /// <returns>Both answers, or <see langword="null"/> when the decision can't be made again.</returns>
    public OutboundReplay Replay(OutboundDecisionRecord record, OutboundRuleSet ruleSet, RuleConfirmation[] reviews = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(ruleSet);

        // Without a version no rule was asked: the gate itself refused. Erased evidence says nothing any more.
        if (string.IsNullOrEmpty(record.RuleSetVersion) || record.DestinationHash is not null)
        {
            return null;
        }

        var facts = reviews is null ? record.Facts : [.. record.Facts.Select(fact => WithReviews(fact, reviews))];
        var then = OutboundRuleEvaluator.Recombine(WithoutOverrides(record.ToDecision()));
        var now = _evaluator.Evaluate(ruleSet, record.Request, new OutboundFacts(facts), record.DecidedUtc, TimeSpan.FromMinutes(Math.Max(1, _options.RetryMinutes)));

        return new OutboundReplay(
            OutboundAuditAnswer.From(then),
            OutboundAuditAnswer.From(now),
            then.Outcome == now.Outcome && GetRefusals(then).SetEquals(GetRefusals(now)));
    }

    private static OutboundFact WithReviews(OutboundFact fact, RuleConfirmation[] reviews)
    {
        if (fact.Key != OutboundFactKeys.SiteRules || fact.As<SiteRulesFact>() is not { } site)
        {
            return fact;
        }

        return OutboundFact.Known(fact.Key, site with { Confirmations = reviews }, fact.Source);
    }

    // A person set a refusal aside: what the rules said is what is compared.
    private static OutboundDecision WithoutOverrides(OutboundDecision decision)
        => decision with { Results = [.. decision.Results.Select(result => result with { Overridden = false })] };

    private static HashSet<(string RuleId, OutboundOutcome Outcome, string ReasonCode)> GetRefusals(OutboundDecision decision)
        => [.. decision.Results
            .Where(result => result.Outcome != OutboundOutcome.Allowed)
            .Select(result => (result.RuleId, result.Outcome, result.ReasonCode))];
}
