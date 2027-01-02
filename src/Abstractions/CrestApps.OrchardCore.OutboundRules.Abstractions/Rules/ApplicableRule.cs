using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.OutboundRules.Rules;

/// <summary>
/// A piece of rule data that applies to a contact because the person can be in its place.
/// </summary>
/// <param name="Definition">The rule.</param>
/// <param name="Version">The version in force on the contact's day at the places.</param>
/// <param name="Places">The places of the person it applies in. A contact has to keep the rule in all of them.</param>
public sealed record ApplicableRule(
    OutboundRuleDefinition Definition,
    OutboundRuleVersion Version,
    IReadOnlyList<RulePlace> Places);
