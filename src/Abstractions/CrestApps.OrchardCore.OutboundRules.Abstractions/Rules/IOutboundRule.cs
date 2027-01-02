using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Rules;

/// <summary>
/// One rule of outbound contact. A rule is a stateless singleton registered with <c>AddOutboundRule&lt;T&gt;()</c>; it
/// reads the request, the facts and the rule data it is given and nothing else, so the same input always gives the same
/// answer, also years later.
/// </summary>
public interface IOutboundRule
{
    /// <summary>
    /// Gets the rule's name, which its results carry when no rule data applied.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the rule's family, one of <see cref="OutboundRuleFamilies"/> or the module's own.
    /// </summary>
    string Family { get; }

    /// <summary>
    /// Gets the keys of the facts the rule reads.
    /// </summary>
    IReadOnlyCollection<string> FactKeys { get; }

    /// <summary>
    /// Returns what the rule says about the contact: one result for each piece of rule data that applies, or one for
    /// the rule itself. None means that the rule doesn't apply. A thrown exception refuses the contact.
    /// </summary>
    /// <param name="context">The contact, its facts and the rules in force.</param>
    IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context);
}
