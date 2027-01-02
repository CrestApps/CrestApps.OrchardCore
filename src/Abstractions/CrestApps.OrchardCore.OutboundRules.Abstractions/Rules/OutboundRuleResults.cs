using System.Globalization;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Rules;

/// <summary>
/// Makes the results of a rule.
/// </summary>
public static class OutboundRuleResults
{
    /// <summary>
    /// Returns a result of a rule without data that has nothing against the contact.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="detail">What it relied on, or <see langword="null"/>.</param>
    public static OutboundRuleResult Pass(this IOutboundRule rule, string detail = null)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return new OutboundRuleResult
        {
            RuleId = rule.Name,
            Family = rule.Family,
            Outcome = OutboundOutcome.Allowed,
            ReasonCode = OutboundReasonCodes.Passed,
            Detail = detail,
            FactKeys = [.. rule.FactKeys],
        };
    }

    /// <summary>
    /// Returns a refusal of a rule without data.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="reasonCode">Why, one of <see cref="OutboundReasonCodes"/>.</param>
    /// <param name="detail">What the reason is about, or <see langword="null"/>.</param>
    public static OutboundRuleResult Refuse(this IOutboundRule rule, string reasonCode, string detail = null)
        => rule.Pass(detail) with
        {
            Outcome = OutboundOutcome.Refused,
            ReasonCode = reasonCode,
        };

    /// <summary>
    /// Returns a "not yet" of a rule without data.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="notBeforeUtc">The first moment the rule has nothing against the contact.</param>
    /// <param name="reasonCode">Why, one of <see cref="OutboundReasonCodes"/>.</param>
    /// <param name="detail">What the reason is about, or <see langword="null"/>.</param>
    public static OutboundRuleResult Wait(this IOutboundRule rule, DateTime notBeforeUtc, string reasonCode, string detail = null)
        => rule.Pass(detail) with
        {
            Outcome = OutboundOutcome.NotBefore,
            NotBeforeUtc = notBeforeUtc,
            ReasonCode = reasonCode,
        };

    /// <summary>
    /// Returns the result as one of a piece of rule data: with its id, its version, its place, and whether it can be
    /// overridden.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <param name="applicable">The rule data.</param>
    public static OutboundRuleResult For(this OutboundRuleResult result, ApplicableRule applicable)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(applicable);

        return result with
        {
            RuleId = applicable.Definition.Id,
            RuleVersion = applicable.Version.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Jurisdiction = applicable.Definition.Jurisdiction,
            Overridable = applicable.Version.Overridable,
        };
    }
}
