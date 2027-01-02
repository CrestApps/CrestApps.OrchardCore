namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// What one rule says about a contact. Every rule that applies leaves one, also when it has nothing against the
/// contact, so the stored decision shows what was checked.
/// </summary>
public sealed record OutboundRuleResult
{
    /// <summary>
    /// Gets the rule's id: the id of its data file, such as <c>us-fl-hours</c>, or the name of a rule without data.
    /// </summary>
    public string RuleId { get; init; }

    /// <summary>
    /// Gets the version of the rule that applied: the day it took effect, or the version of a rule without data.
    /// </summary>
    public string RuleVersion { get; init; }

    /// <summary>
    /// Gets the rule's family, one of <see cref="OutboundRuleFamilies"/>.
    /// </summary>
    public string Family { get; init; }

    /// <summary>
    /// Gets the place whose rule it is, such as <c>US-FL</c>; empty for a rule of the site or the platform.
    /// </summary>
    public string Jurisdiction { get; init; }

    /// <summary>
    /// Gets what the rule says.
    /// </summary>
    public OutboundOutcome Outcome { get; init; }

    /// <summary>
    /// Gets the first moment the rule has nothing against the contact, when the outcome is
    /// <see cref="OutboundOutcome.NotBefore"/>.
    /// </summary>
    public DateTime? NotBeforeUtc { get; init; }

    /// <summary>
    /// Gets until when the rule has nothing against the contact, such as the end of the hours; <see langword="null"/>
    /// when it knows no end. A permit never outlives it.
    /// </summary>
    public DateTime? ValidUntilUtc { get; init; }

    /// <summary>
    /// Gets a value indicating whether the result counts. A family that only records says what it would have done.
    /// </summary>
    public bool Enforced { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether a person with the permission can override the refusal.
    /// </summary>
    public bool Overridable { get; init; }

    /// <summary>
    /// Gets a value indicating whether an override set the result aside.
    /// </summary>
    public bool Overridden { get; init; }

    /// <summary>
    /// Gets why, one of <see cref="OutboundReasonCodes"/>.
    /// </summary>
    public string ReasonCode { get; init; }

    /// <summary>
    /// Gets the name of what the reason is about, such as the list a number is on or the consent the rule relied on.
    /// </summary>
    public string Detail { get; init; }

    /// <summary>
    /// Gets the keys of the facts the rule read.
    /// </summary>
    public IReadOnlyList<string> FactKeys { get; init; } = [];

    /// <summary>
    /// Gets the duties the caller takes on when the contact is made.
    /// </summary>
    public IReadOnlyList<OutboundObligation> Obligations { get; init; } = [];
}
