using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// An insight card: a signal the nightly detection found in the site's records (a spike in ticket volume, an agreement
/// at risk) with its reasons, kept until a person dismisses it or marks it handled, or the signal clears. The reasons
/// are deterministic; an AI model may draft an explanation and a next step, which a person accepts before the card shows
/// them.
/// </summary>
public sealed class ProfessionalServicesInsight
{
    /// <summary>
    /// Gets or sets the ID of the insight.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets what the insight is about.
    /// </summary>
    public ProfessionalServicesInsightKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the insight is about: <see cref="ProfessionalServicesInsightSubjects.Site"/>,
    /// <see cref="ProfessionalServicesInsightSubjects.Desk"/>, <see cref="ProfessionalServicesInsightSubjects.Account"/> or
    /// <see cref="ProfessionalServicesInsightSubjects.Agreement"/>.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the ID of the record; empty for the site.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the name of the record when it was detected, such as an agreement's number and name.
    /// </summary>
    public string SubjectName { get; set; }

    /// <summary>
    /// Gets or sets the account of the record, if it has one.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets how much the insight matters.
    /// </summary>
    public ProfessionalServicesInsightSeverity Severity { get; set; }

    /// <summary>
    /// Gets or sets where the insight stands.
    /// </summary>
    public ProfessionalServicesInsightStatus Status { get; set; }

    /// <summary>
    /// Gets or sets what identifies the signal: the kinds of its reasons and its severity. A dismissed or handled
    /// insight opens again only when this changes.
    /// </summary>
    public string Fingerprint { get; set; }

    /// <summary>
    /// Gets or sets why the insight was raised.
    /// </summary>
    public List<ProfessionalServicesInsightReason> Reasons { get; set; } = [];

    /// <summary>
    /// Gets or sets the last local day the detection looked at.
    /// </summary>
    public DateOnly AsOf { get; set; }

    /// <summary>
    /// Gets or sets when the current signal was first found, in UTC.
    /// </summary>
    public DateTime DetectedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the detection last found the signal, in UTC.
    /// </summary>
    public DateTime LastSeenUtc { get; set; }

    /// <summary>
    /// Gets or sets when a person dismissed it or marked it handled, or when the signal cleared, in UTC.
    /// </summary>
    public DateTime? StatusChangedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who dismissed it or marked it handled.
    /// </summary>
    public string StatusChangedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the explanation a person accepted from an AI draft.
    /// </summary>
    public string Explanation { get; set; }

    /// <summary>
    /// Gets or sets the next step a person accepted from an AI draft.
    /// </summary>
    public string NextStep { get; set; }

    /// <summary>
    /// Gets or sets the AI suggestion the explanation came from.
    /// </summary>
    public string ExplanationSuggestionId { get; set; }

    /// <summary>
    /// Gets or sets the user who accepted the explanation.
    /// </summary>
    public string ExplainedByUserId { get; set; }

    /// <summary>
    /// Gets or sets when the explanation was accepted, in UTC.
    /// </summary>
    public DateTime? ExplainedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the person this copy was made for may change the card, for its buttons. Only
    /// <see cref="ProfessionalServicesInsightAccess"/> sets it, on the copy it returns; it is never kept with the card.
    /// </summary>
    [JsonIgnore]
    public bool CanManage { get; set; }
}
