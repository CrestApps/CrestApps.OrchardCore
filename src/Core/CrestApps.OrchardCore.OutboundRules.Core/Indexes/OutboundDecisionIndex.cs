using CrestApps.OrchardCore.OutboundRules.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// The index of the stored decisions.
/// </summary>
public sealed class OutboundDecisionIndex : MapIndex
{
    /// <summary>
    /// The longest attempt key.
    /// </summary>
    public const int AttemptKeyLength = 200;

    /// <summary>
    /// The length of a number or of the hash that takes its place.
    /// </summary>
    public const int DestinationLength = 80;

    /// <summary>
    /// The longest reference of a person, its kind included.
    /// </summary>
    public const int PartyLength = 150;

    /// <summary>
    /// Gets or sets the identifier of the document, which long work reads on from.
    /// </summary>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the decision's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the attempt's key, which is unique.
    /// </summary>
    public string AttemptKey { get; set; }

    /// <summary>
    /// Gets or sets the path.
    /// </summary>
    public string SourceKey { get; set; }

    /// <summary>
    /// Gets or sets the channel.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the number, or its hash after an erasure.
    /// </summary>
    public string Destination { get; set; }

    /// <summary>
    /// Gets or sets the person, as <c>kind:id</c>.
    /// </summary>
    public string Party { get; set; }

    /// <summary>
    /// Gets or sets the purpose.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets what was decided, an <see cref="OutboundOutcome"/>.
    /// </summary>
    public int Outcome { get; set; }

    /// <summary>
    /// Gets or sets why.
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
    /// Gets or sets the campaign.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record the contact is about.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the contact is about.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets how far the attempt got, an <see cref="OutboundAttemptState"/>.
    /// </summary>
    public int AttemptState { get; set; }

    /// <summary>
    /// Gets or sets whether somebody set a refusal aside.
    /// </summary>
    public bool HasOverride { get; set; }

    /// <summary>
    /// Gets or sets whether a duty wasn't done.
    /// </summary>
    public bool HasMissedObligation { get; set; }

    /// <summary>
    /// Gets or sets when it was first decided.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the attempt counts for caps: when the carrier was asked, or when a permit was issued that isn't
    /// used yet. Empty for one that was never made.
    /// </summary>
    public DateTime? CountedUtc { get; set; }

    /// <summary>
    /// Gets or sets when an unused permit ends, after which the attempt no longer counts. Empty once the carrier was
    /// asked.
    /// </summary>
    public DateTime? CountedUntilUtc { get; set; }
}
