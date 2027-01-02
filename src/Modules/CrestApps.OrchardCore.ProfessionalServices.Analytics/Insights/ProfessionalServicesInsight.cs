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

/// <summary>
/// What an insight is about.
/// </summary>
public enum ProfessionalServicesInsightKind
{
    /// <summary>
    /// More tickets than usual: on the site, a desk or an account.
    /// </summary>
    TicketVolume,

    /// <summary>
    /// An agreement showing signs of trouble: entitlement burn, an end without a renewal, margin, service level
    /// breaches or rising tickets.
    /// </summary>
    AtRiskAgreement,
}

/// <summary>
/// How much an insight matters.
/// </summary>
public enum ProfessionalServicesInsightSeverity
{
    /// <summary>
    /// Worth a look.
    /// </summary>
    Medium = 1,

    /// <summary>
    /// Needs attention.
    /// </summary>
    High = 2,
}

/// <summary>
/// Where an insight stands.
/// </summary>
public enum ProfessionalServicesInsightStatus
{
    /// <summary>
    /// Found and waiting for a person.
    /// </summary>
    Open,

    /// <summary>
    /// A person said it needs nothing; it stays dismissed while its signal is the same.
    /// </summary>
    Dismissed,

    /// <summary>
    /// A person dealt with it; it stays handled while its signal is the same.
    /// </summary>
    Handled,

    /// <summary>
    /// The detection no longer finds the signal.
    /// </summary>
    Cleared,
}

/// <summary>
/// The kinds of record an insight is about.
/// </summary>
public static class ProfessionalServicesInsightSubjects
{
    /// <summary>The whole site.</summary>
    public const string Site = "Site";

    /// <summary>A ticket desk.</summary>
    public const string Desk = "Desk";

    /// <summary>An account.</summary>
    public const string Account = "Account";

    /// <summary>An agreement.</summary>
    public const string Agreement = "Agreement";
}

/// <summary>
/// A reason for an insight: its code and the figures that explain it. The card writes the sentence in the viewer's
/// language from them.
/// </summary>
public sealed class ProfessionalServicesInsightReason
{
    /// <summary>
    /// Gets or sets the reason's code, one of <see cref="ProfessionalServicesInsightReasons"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets how much the reason matters.
    /// </summary>
    public ProfessionalServicesInsightSeverity Severity { get; set; }

    /// <summary>
    /// Gets or sets whether the reason holds money, so only people with
    /// <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials"/> see it.
    /// </summary>
    public bool Financial { get; set; }

    /// <summary>
    /// Gets or sets the count the reason is about, such as the tickets of the latest days.
    /// </summary>
    public int? Count { get; set; }

    /// <summary>
    /// Gets or sets the figure the reason compares, such as the usual tickets or the share of the period gone.
    /// </summary>
    public decimal? Baseline { get; set; }

    /// <summary>
    /// Gets or sets the percent of the reason, such as the increase or the share used.
    /// </summary>
    public decimal? Percent { get; set; }

    /// <summary>
    /// Gets or sets an amount, such as a profit, in <see cref="Currency"/>.
    /// </summary>
    public decimal? Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets a day, such as the last day of an agreement or the day an entitlement runs out.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the days the reason covers.
    /// </summary>
    public int? Days { get; set; }

    /// <summary>
    /// Gets or sets a name, such as an entitlement's.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the tickets the reason was counted from, so a person sees it only when they may see every one of
    /// them; <see langword="null"/> when the reason counts no ticket.
    /// </summary>
    public ProfessionalServicesInsightTicketEvidence Tickets { get; set; }
}

/// <summary>
/// The tickets a reason was counted from: those created in a range, of an account or a desk, or of the whole site.
/// </summary>
public sealed class ProfessionalServicesInsightTicketEvidence
{
    /// <summary>
    /// Gets or sets the account of the tickets, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the desk of the tickets, or <see langword="null"/>.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the first instant of the range, in UTC.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the instant after the range, in UTC.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets how many tickets were counted.
    /// </summary>
    public int Count { get; set; }
}

/// <summary>
/// The codes of the reasons of insights.
/// </summary>
public static class ProfessionalServicesInsightReasons
{
    /// <summary>More tickets in the latest days than usual.</summary>
    public const string TicketSpike = "TicketSpike";

    /// <summary>An entitlement used faster than its period passes.</summary>
    public const string EntitlementBurn = "EntitlementBurn";

    /// <summary>An agreement ends soon and has no renewal.</summary>
    public const string EndingWithoutRenewal = "EndingWithoutRenewal";

    /// <summary>An agreement cost more than it brought in.</summary>
    public const string NegativeMargin = "NegativeMargin";

    /// <summary>An agreement's margin is under the minimum.</summary>
    public const string LowMargin = "LowMargin";

    /// <summary>The account's tickets missed service level targets.</summary>
    public const string SlaBreaches = "SlaBreaches";

    /// <summary>The account opens more tickets than usual.</summary>
    public const string RisingTickets = "RisingTickets";
}
