using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// A rule of what an agreement covers (<see cref="Include"/>) or leaves out. A rule matches work when every criterion it
/// names matches; an empty list names nothing, so a rule with no criteria matches all work. The more kinds of criteria a
/// matching include rule names, the more specific the agreement's coverage is.
/// </summary>
public sealed class CoverageRule
{
    /// <summary>
    /// Gets or sets whether the rule covers the work it matches (<see langword="true"/>) or leaves it out.
    /// </summary>
    public bool Include { get; set; } = true;

    /// <summary>
    /// Gets or sets the work roles the rule matches (Rates work roles).
    /// </summary>
    public List<string> WorkRoleIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the Time Tracker stages the rule matches.
    /// </summary>
    public List<string> TimeStageIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the filters on the work's subject that consumers register, such as a ticket's desk or type.
    /// </summary>
    public List<CoverageSubjectFilter> SubjectFilters { get; set; } = [];

    /// <summary>
    /// Gets or sets the time window the work must start in or outside of, if any.
    /// </summary>
    public CoverageTimeWindow TimeWindow { get; set; }

    /// <summary>
    /// Gets or sets the sites the rule matches.
    /// </summary>
    public List<string> SiteIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the rate card the work this include rule covers is priced with, if any.
    /// </summary>
    public string RateCardId { get; set; }
}

/// <summary>
/// A filter on the work's subject, by a kind a consumer registers (<c>AddCoverageSubjectFilter</c>), such as
/// <c>Desk</c>, <c>TicketType</c> or <c>Category</c>; Agreements itself registers <c>RecordKind</c>.
/// </summary>
public sealed class CoverageSubjectFilter
{
    /// <summary>
    /// Gets or sets the filter's kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the values it matches.
    /// </summary>
    public List<string> Values { get; set; } = [];
}

/// <summary>
/// A time window of a coverage rule: inside or outside the open hours of a Business Hours schedule.
/// </summary>
public sealed class CoverageTimeWindow
{
    /// <summary>
    /// Gets or sets the Business Hours schedule.
    /// </summary>
    public string HoursScheduleId { get; set; }

    /// <summary>
    /// Gets or sets whether the rule matches work started inside the open hours (<see langword="true"/>) or outside.
    /// </summary>
    public bool Inside { get; set; } = true;
}

/// <summary>
/// The work to find the covering agreement of (plan M09 F).
/// </summary>
public sealed class CoverageRequest
{
    /// <summary>
    /// Gets or sets the account the work is for. Required.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the day of the work, in the agreements' time zone. Required.
    /// </summary>
    public DateOnly? WorkDate { get; set; }

    /// <summary>
    /// Gets or sets when the work started, in UTC; only time windows read it, and without it a time window matches
    /// neither inside nor outside.
    /// </summary>
    public DateTime? WorkStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the record the work is on, such as a ticket.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the work role, if known.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Time Tracker stage, if known.
    /// </summary>
    public string TimeStageId { get; set; }

    /// <summary>
    /// Gets or sets the site, if known.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets the subject's values the caller already knows, by filter kind (such as a new ticket's desk); the others are
    /// asked of the registered subject filters.
    /// </summary>
    public IDictionary<string, string> SubjectValues { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The agreement that covers work, and why (plan M09 F).
/// </summary>
public sealed class CoverageDecision
{
    /// <summary>
    /// Gets or sets the covering agreement; <see langword="null"/> when nothing covers the work, which is then charged to
    /// nothing and billed at standard rates.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the entitlement the work draws: the agreement's first unlimited one, else hours, money, incidents.
    /// </summary>
    public string EntitlementId { get; set; }

    /// <summary>
    /// Gets or sets the rate card of the most specific matching include rule, if it names one.
    /// </summary>
    public string RateCardId { get; set; }

    /// <summary>
    /// Gets or sets why, one of <see cref="CoverageReasons"/> or <c>excluded-by-{agreementId}</c>.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets why the request was refused (<see cref="CoverageReasons.AccountRequired"/>,
    /// <see cref="CoverageReasons.WorkDateRequired"/>); <see langword="null"/> otherwise.
    /// </summary>
    public string Error { get; set; }
}

/// <summary>
/// The reasons of a <see cref="CoverageDecision"/>.
/// </summary>
public static class CoverageReasons
{
    /// <summary>No agreement of the account is in force on the work date.</summary>
    public const string NoAgreementInForce = "no-agreement-in-force";

    /// <summary>Agreements are in force, but none covers the work.</summary>
    public const string NotCovered = "not-covered";

    /// <summary>The prefix of the reason given when an agreement that ranks first leaves the work out.</summary>
    public const string ExcludedByPrefix = "excluded-by-";

    /// <summary>The winner is not an umbrella agreement and the next is.</summary>
    public const string NonUmbrellaFirst = "non-umbrella-first";

    /// <summary>The winner's coverage is more specific.</summary>
    public const string MostSpecific = "most-specific";

    /// <summary>The winner started earlier.</summary>
    public const string EarliestStart = "earliest-start";

    /// <summary>The winner is the account's default agreement.</summary>
    public const string AccountDefault = "account-default";

    /// <summary>The winner's number is lower.</summary>
    public const string LowestNumber = "lowest-number";

    /// <summary>Only one agreement covers the work.</summary>
    public const string OnlyMatch = "only-match";

    /// <summary>The request has no account.</summary>
    public const string AccountRequired = "account-required";

    /// <summary>The request has no work date.</summary>
    public const string WorkDateRequired = "work-date-required";
}

/// <summary>
/// The coverage subject filter kinds Agreements gives itself.
/// </summary>
public static class CoverageSubjectKinds
{
    /// <summary>
    /// The record kind of the work's subject, such as <c>Ticket</c> or <c>Project</c>.
    /// </summary>
    public const string RecordKind = "RecordKind";
}