using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// The stored decision of one attempt: what was asked, what was known, what every rule said, and what came of it. It
/// is the evidence that a contact was allowed, and it can be judged again later.
/// </summary>
public sealed class OutboundDecisionRecord
{
    /// <summary>
    /// Gets or sets the id of the document.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the decision's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the attempt's key, of which there is one record.
    /// </summary>
    public string AttemptKey { get; set; }

    /// <summary>
    /// Gets or sets the contact that was asked about. After an erasure it has no number.
    /// </summary>
    public OutboundContactRequest Request { get; set; }

    /// <summary>
    /// Gets or sets a keyed hash of the number, once the number was erased.
    /// </summary>
    public string DestinationHash { get; set; }

    /// <summary>
    /// Gets or sets the facts the newest decision was based on.
    /// </summary>
    public OutboundFact[] Facts { get; set; } = [];

    /// <summary>
    /// Gets or sets what was decided last.
    /// </summary>
    public OutboundOutcome Outcome { get; set; }

    /// <summary>
    /// Gets or sets when it can be asked again.
    /// </summary>
    public DateTime? NotBeforeUtc { get; set; }

    /// <summary>
    /// Gets or sets until when the decision can hold.
    /// </summary>
    public DateTime? ValidUntilUtc { get; set; }

    /// <summary>
    /// Gets or sets why the contact isn't allowed, one of <see cref="OutboundReasonCodes"/>.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets the rule that decided.
    /// </summary>
    public string RuleId { get; set; }

    /// <summary>
    /// Gets or sets the version of the rule data.
    /// </summary>
    public string RuleSetVersion { get; set; }

    /// <summary>
    /// Gets or sets what every rule said.
    /// </summary>
    public OutboundRuleResult[] Results { get; set; } = [];

    /// <summary>
    /// Gets or sets the duties that come with the permission.
    /// </summary>
    public OutboundObligation[] Obligations { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was first decided.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was decided last.
    /// </summary>
    public DateTime DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets the newest permit, or <see langword="null"/> when none was issued.
    /// </summary>
    public OutboundPermitState Permit { get; set; }

    /// <summary>
    /// Gets or sets the parts of the attempt a leg was made for, with the time. The carrier refusing one takes it out.
    /// </summary>
    public Dictionary<string, DateTime> UsedRoles { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets how far the attempt got.
    /// </summary>
    public OutboundAttemptState AttemptState { get; set; }

    /// <summary>
    /// Gets or sets when the carrier was asked first.
    /// </summary>
    public DateTime? AttemptedUtc { get; set; }

    /// <summary>
    /// Gets or sets the carrier's id of the call or message.
    /// </summary>
    public string ProviderReference { get; set; }

    /// <summary>
    /// Gets or sets the duties reported as done.
    /// </summary>
    public HashSet<string> DoneObligations { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the duties that weren't done when the contact ended.
    /// </summary>
    public string[] MissedObligations { get; set; } = [];

    /// <summary>
    /// Gets or sets when the contact ended.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets the refusals people set aside for this attempt.
    /// </summary>
    public OutboundOverride[] Overrides { get; set; } = [];

    /// <summary>
    /// Returns the decision as the gate answers it.
    /// </summary>
    public OutboundDecision ToDecision()
        => new()
        {
            DecisionId = ItemId,
            AttemptKey = AttemptKey,
            Outcome = Outcome,
            NotBeforeUtc = NotBeforeUtc,
            ValidUntilUtc = ValidUntilUtc,
            DecidedUtc = DecidedUtc,
            RuleSetVersion = RuleSetVersion,
            Purpose = Request?.Purpose,
            Results = Results,
            Obligations = Obligations,
            PermittedCallerIds = Request?.CallerId.HasValue == true ? [Request.CallerId] : [],
        };

    /// <summary>
    /// Takes over a new decision.
    /// </summary>
    /// <param name="decision">The decision.</param>
    /// <param name="facts">The facts it is based on.</param>
    public void Apply(OutboundDecision decision, IEnumerable<OutboundFact> facts)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(facts);

        Facts = [.. facts.OrderBy(fact => fact.Key, StringComparer.Ordinal)];
        Outcome = decision.Outcome;
        NotBeforeUtc = decision.NotBeforeUtc;
        ValidUntilUtc = decision.ValidUntilUtc;
        ReasonCode = decision.ReasonCode;
        RuleId = decision.DecidingResult?.RuleId;
        RuleSetVersion = decision.RuleSetVersion;
        Results = [.. decision.Results];
        Obligations = [.. decision.Obligations];
        DecidedUtc = decision.DecidedUtc;
    }

    /// <summary>
    /// Takes the person out of the record. What was asked, known and decided stays.
    /// </summary>
    /// <param name="destinationHash">The hash of the number, made with the site's key.</param>
    public void Erase(string destinationHash)
    {
        ArgumentException.ThrowIfNullOrEmpty(destinationHash);

        DestinationHash = destinationHash;
        Permit = null;
        ProviderReference = null;

        foreach (var item in Overrides)
        {
            item.Destination = default;
        }

        Request = Request with
        {
            Destination = default,
            OriginalCallerId = default,
            Party = null,
            CallbackRequest = Request.CallbackRequest is null ? null : Request.CallbackRequest with { Number = default },
            Properties = new Dictionary<string, string>(StringComparer.Ordinal),
        };
    }
}
