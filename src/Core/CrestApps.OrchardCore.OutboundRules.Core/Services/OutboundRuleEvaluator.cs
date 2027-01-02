using System.Globalization;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Judges a contact. It is pure: it reads what it is given and no store, clock or service, so a stored decision can be
/// judged again with the same result, and a preview judges like the real thing.
/// </summary>
public sealed class OutboundRuleEvaluator
{
    // What a person said, where the platform may never call, and whether it can be judged at all don't wait for a site
    // to be ready.
    private static readonly string[] _alwaysEnforced =
    [
        OutboundRuleFamilies.Destination,
        OutboundRuleFamilies.OptOut,
        OutboundRuleFamilies.Registry,
    ];

    private readonly IOutboundRule[] _rules;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleEvaluator"/> class.
    /// </summary>
    /// <param name="rules">The registered rules.</param>
    public OutboundRuleEvaluator(IEnumerable<IOutboundRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        // The order of the results is part of the record, and doesn't depend on which feature was enabled first.
        _rules = rules.OrderBy(rule => rule.Name, StringComparer.Ordinal).ToArray();
        FactKeys = _rules.SelectMany(rule => rule.FactKeys).Append(OutboundFactKeys.SiteRules).Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Gets the keys of the facts the rules read.
    /// </summary>
    public IReadOnlyCollection<string> FactKeys { get; }

    /// <summary>
    /// Returns whether a family always refuses, whatever the host configured.
    /// </summary>
    /// <param name="family">The family.</param>
    public static bool IsAlwaysEnforced(string family)
        => _alwaysEnforced.Contains(family, StringComparer.Ordinal);

    /// <summary>
    /// Judges a contact against every rule. A refusal wins over a "not yet", and a "not yet" over a permission; the
    /// latest time wins between two of them.
    /// </summary>
    /// <param name="ruleSet">The rules in force.</param>
    /// <param name="request">The contact, with its channel, purpose and technology filled in.</param>
    /// <param name="facts">The facts.</param>
    /// <param name="nowUtc">The time to judge it for.</param>
    /// <param name="retryDelay">How long to wait when a fact couldn't be read; ten minutes by default.</param>
    /// <param name="asIfEnforced">Whether a family that only records counts too.</param>
    public OutboundDecision Evaluate(
        OutboundRuleSet ruleSet,
        OutboundContactRequest request,
        OutboundFacts facts,
        DateTime nowUtc,
        TimeSpan? retryDelay = null,
        bool asIfEnforced = false)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(facts);

        var context = new OutboundRuleContext(request, facts, ruleSet, nowUtc, retryDelay);
        var results = new List<OutboundRuleResult>();

        if (_rules.Length == 0)
        {
            results.Add(CreateRefusal(OutboundReasonCodes.NoRules, detail: null));
        }

        foreach (var rule in _rules)
        {
            foreach (var result in Judge(rule, context))
            {
                results.Add(result with
                {
                    // A check that failed or doesn't exist is no family's: nothing could be said, so nothing passes.
                    Enforced = asIfEnforced ||
                        result.ReasonCode is OutboundReasonCodes.GateUnavailable or OutboundReasonCodes.NoRules ||
                        IsAlwaysEnforced(result.Family) ||
                        !context.Site.RecordOnlyFamilies.Contains(result.Family, StringComparer.Ordinal),
                });
            }
        }

        return Combine(results, context, ruleSet);
    }

    /// <summary>
    /// Returns the decision that follows from what every rule said.
    /// </summary>
    /// <param name="decision">The decision whose results may have changed, such as by an override.</param>
    public static OutboundDecision Recombine(OutboundDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var counted = decision.Results.Where(result => result.Enforced && !result.Overridden).ToArray();
        var outcome = counted.Length == 0 ? OutboundOutcome.Allowed : counted.Max(result => result.Outcome);

        return decision with
        {
            Outcome = outcome,
            NotBeforeUtc = outcome == OutboundOutcome.NotBefore
                ? counted.Where(result => result.Outcome == OutboundOutcome.NotBefore).Max(result => result.NotBeforeUtc ?? decision.DecidedUtc)
                : null,
            ValidUntilUtc = counted.Where(result => result.ValidUntilUtc is not null).Min(result => result.ValidUntilUtc),
        };
    }

    /// <summary>
    /// Returns a refusal that no rule gave, such as of a path that isn't registered.
    /// </summary>
    /// <param name="reasonCode">Why.</param>
    /// <param name="detail">What it is about, or <see langword="null"/>.</param>
    public static OutboundRuleResult CreateRefusal(string reasonCode, string detail)
        => new()
        {
            RuleId = "gate",
            Family = OutboundRuleFamilies.Coverage,
            Outcome = OutboundOutcome.Refused,
            ReasonCode = reasonCode,
            Detail = detail,
        };

    private static List<OutboundRuleResult> Judge(IOutboundRule rule, OutboundRuleContext context)
    {
        try
        {
            return rule.Evaluate(context).ToList();
        }
        catch (Exception exception)
        {
            // A rule that fails can't be skipped: what it would have said is unknown. The record names it.
            return
            [
                CreateRefusal(OutboundReasonCodes.GateUnavailable, exception.GetType().Name) with
                {
                    RuleId = rule.Name,
                },
            ];
        }
    }

    private static OutboundDecision Combine(List<OutboundRuleResult> results, OutboundRuleContext context, OutboundRuleSet ruleSet)
        => Recombine(new OutboundDecision
        {
            AttemptKey = context.Request.AttemptKey,
            DecidedUtc = context.NowUtc,
            RuleSetVersion = ruleSet.Version,
            Purpose = context.Request.Purpose,
            Results = results,
            Obligations = CombineObligations(results),
            PermittedCallerIds = context.Request.CallerId.HasValue ? [context.Request.CallerId] : [],
        });

    private static List<OutboundObligation> CombineObligations(List<OutboundRuleResult> results)
    {
        var obligations = new Dictionary<string, OutboundObligation>(StringComparer.Ordinal);

        foreach (var obligation in results.Where(result => result.Enforced).SelectMany(result => result.Obligations))
        {
            // Two places can ask for the same duty with another figure, such as how long to ring: the larger keeps both.
            if (!obligations.TryGetValue(obligation.Kind, out var known) || ToNumber(obligation.Value) > ToNumber(known.Value))
            {
                obligations[obligation.Kind] = obligation;
            }
        }

        return [.. obligations.Values.OrderBy(obligation => obligation.Kind, StringComparer.Ordinal)];

        static double ToNumber(string value)
            => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.MinValue;
    }
}
