using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// The answer to an <see cref="OutboundContactRequest"/>: whether the contact may be made now, with what every rule
/// said about it. Any refusal refuses, and the latest "not before" wins.
/// </summary>
public sealed record OutboundDecision
{
    /// <summary>
    /// Gets the id of the stored decision, or <see langword="null"/> when nothing was stored (a preview).
    /// </summary>
    public string DecisionId { get; init; }

    /// <summary>
    /// Gets the key of the attempt the decision is about.
    /// </summary>
    public string AttemptKey { get; init; }

    /// <summary>
    /// Gets what was decided.
    /// </summary>
    public OutboundOutcome Outcome { get; init; }

    /// <summary>
    /// Gets when the contact can be asked about again, when the outcome is <see cref="OutboundOutcome.NotBefore"/>.
    /// </summary>
    public DateTime? NotBeforeUtc { get; init; }

    /// <summary>
    /// Gets until when the decision can hold, such as the end of the hours; <see langword="null"/> when no rule knows an
    /// end.
    /// </summary>
    public DateTime? ValidUntilUtc { get; init; }

    /// <summary>
    /// Gets when it was decided.
    /// </summary>
    public DateTime DecidedUtc { get; init; }

    /// <summary>
    /// Gets the version of the rule data it was decided with.
    /// </summary>
    public string RuleSetVersion { get; init; }

    /// <summary>
    /// Gets the purpose the contact was judged as.
    /// </summary>
    public string Purpose { get; init; }

    /// <summary>
    /// Gets what each rule said.
    /// </summary>
    public IReadOnlyList<OutboundRuleResult> Results { get; init; } = [];

    /// <summary>
    /// Gets the duties that come with the permission.
    /// </summary>
    public IReadOnlyList<OutboundObligation> Obligations { get; init; } = [];

    /// <summary>
    /// Gets the numbers that may be shown to the person; empty when no rule limits them.
    /// </summary>
    public IReadOnlyList<PhoneNumber> PermittedCallerIds { get; init; } = [];

    /// <summary>
    /// Gets the facts it was decided on. Only a preview carries them: a stored decision keeps them in its record.
    /// </summary>
    public IReadOnlyCollection<OutboundFact> Facts { get; init; } = [];

    /// <summary>
    /// Gets whether the contact may be made now.
    /// </summary>
    public bool IsAllowed => Outcome == OutboundOutcome.Allowed;

    /// <summary>
    /// Gets the result that decided, the first enforced one with the decision's outcome; or <see langword="null"/>
    /// when the contact is allowed.
    /// </summary>
    public OutboundRuleResult DecidingResult
        => Outcome == OutboundOutcome.Allowed
            ? null
            : Results.FirstOrDefault(result => result.Enforced && !result.Overridden && result.Outcome == Outcome &&
                (Outcome != OutboundOutcome.NotBefore || result.NotBeforeUtc == NotBeforeUtc));

    /// <summary>
    /// Gets why the contact isn't allowed, one of <see cref="OutboundReasonCodes"/>.
    /// </summary>
    public string ReasonCode
        => Outcome == OutboundOutcome.Allowed
            ? OutboundReasonCodes.Passed
            : DecidingResult?.ReasonCode ?? OutboundReasonCodes.GateUnavailable;

    /// <summary>
    /// Gets the refusals a person with the right permission may set aside. It is empty when at least one refusal is
    /// final, because setting the others aside would change nothing.
    /// </summary>
    public IReadOnlyList<OutboundRuleResult> OverridableResults
    {
        get
        {
            OutboundRuleResult[] blocking = [.. Results.Where(result => result.Enforced && !result.Overridden && result.Outcome != OutboundOutcome.Allowed)];

            return blocking.All(result => result.Overridable) ? blocking : [];
        }
    }
}
