namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// The short readable identifiers the generated records use for lookups (work roles, stages, desks, statuses). They
/// follow the golden fixture convention of <c>tests/fixtures/psa/README.md</c>; a benchmark creates one real record per
/// identifier and maps the identifier to it.
/// </summary>
public static class ProfessionalServicesReferenceVocabulary
{
    /// <summary>
    /// The work roles of staff members.
    /// </summary>
    public static IReadOnlyList<string> WorkRoles { get; } = ["role-tech", "role-engineer", "role-consultant", "role-pm"];

    /// <summary>
    /// The Time Tracker stages time entries are logged in.
    /// </summary>
    public static IReadOnlyList<string> Stages { get; } = ["stage-remote", "stage-onsite", "stage-after-hours", "stage-internal"];

    /// <summary>
    /// The stages whose category is Billable (decision D-11); <c>stage-internal</c> is not billable.
    /// </summary>
    public static IReadOnlyList<string> BillableStages { get; } = ["stage-remote", "stage-onsite", "stage-after-hours"];

    /// <summary>
    /// The service desks tickets are filed in.
    /// </summary>
    public static IReadOnlyList<string> Desks { get; } = ["desk-service", "desk-projects", "desk-billing", "desk-onboarding"];

    /// <summary>
    /// The ticket statuses; <c>Resolved</c> and <c>Closed</c> tickets have a closing time.
    /// </summary>
    public static IReadOnlyList<string> TicketStatuses { get; } = ["New", "Open", "Waiting", "Resolved", "Closed"];

    /// <summary>
    /// The ticket priorities.
    /// </summary>
    public static IReadOnlyList<string> TicketPriorities { get; } = ["Low", "Normal", "High", "Urgent"];

    /// <summary>
    /// The account service tiers: the first 5% of accounts are Gold, the next 20% Silver, the rest Bronze.
    /// </summary>
    public static IReadOnlyList<string> AccountTiers { get; } = ["Gold", "Silver", "Bronze"];

    /// <summary>
    /// The project statuses.
    /// </summary>
    public static IReadOnlyList<string> ProjectStatuses { get; } = ["Planned", "Active", "OnHold", "Completed"];

    /// <summary>
    /// The approval statuses of time entries.
    /// </summary>
    public static IReadOnlyList<string> TimeEntryStatuses { get; } = ["Draft", "Submitted", "Approved"];

    /// <summary>
    /// The kinds of record time is logged against.
    /// </summary>
    public static IReadOnlyList<string> SubjectKinds { get; } = ["Ticket", "ProjectTask"];

    /// <summary>
    /// The IANA time zones of staff members and accounts.
    /// </summary>
    public static IReadOnlyList<string> TimeZones { get; } = ["America/New_York", "America/Chicago", "America/Denver", "America/Los_Angeles", "Europe/London"];
}
