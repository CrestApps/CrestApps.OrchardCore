namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

/// <summary>
/// The records the professional services KPIs are computed from, joined by ID from the blocks' published data sets. Days are the site's
/// local days; instants are UTC. Money is in <see cref="Currency"/>.
/// </summary>
public sealed class ProfessionalServicesKpiData
{
    /// <summary>
    /// Gets or sets the currency of the amounts.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets what the KPIs leave out: data sets that couldn't be read or were cut off, and amounts with no rate
    /// to <see cref="Currency"/>.
    /// </summary>
    public List<KpiDataIssue> Issues { get; set; } = [];

    /// <summary>
    /// Gets or sets the people whose time is counted, with their work role and capacity in the period.
    /// </summary>
    public List<KpiStaff> Staff { get; set; } = [];

    /// <summary>
    /// Gets or sets the Time Tracker stages.
    /// </summary>
    public List<KpiStage> Stages { get; set; } = [];

    /// <summary>
    /// Gets or sets the standard bill rate per hour by work role.
    /// </summary>
    public Dictionary<string, decimal> StandardRates { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the approved time entries.
    /// </summary>
    public List<KpiTimeEntry> TimeEntries { get; set; } = [];

    /// <summary>
    /// Gets or sets the expected time approvals.
    /// </summary>
    public List<KpiTimeApproval> TimeApprovals { get; set; } = [];

    /// <summary>
    /// Gets or sets the tickets.
    /// </summary>
    public List<KpiTicket> Tickets { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreements.
    /// </summary>
    public List<KpiAgreement> Agreements { get; set; } = [];

    /// <summary>
    /// Gets or sets the invoices.
    /// </summary>
    public List<KpiInvoice> Invoices { get; set; } = [];

    /// <summary>
    /// Gets or sets the approved billable items.
    /// </summary>
    public List<KpiBillableItem> BillableItems { get; set; } = [];

    /// <summary>
    /// Gets or sets the profitability of the agreements in the period asked for, as the Agreements block computes it.
    /// </summary>
    public List<AgreementEconomics> AgreementEconomics { get; set; } = [];

    /// <summary>
    /// Gets or sets the projects.
    /// </summary>
    public List<KpiProject> Projects { get; set; } = [];

    /// <summary>
    /// Gets or sets the changes.
    /// </summary>
    public List<KpiChange> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets the work orders.
    /// </summary>
    public List<KpiWorkOrder> WorkOrders { get; set; } = [];

    /// <summary>
    /// Gets or sets the account health signals per account, 0 to 100 by signal kind.
    /// </summary>
    public List<KpiAccountSignals> AccountSignals { get; set; } = [];

    /// <summary>
    /// Gets or sets the balance of each entitlement of the agreements in force, in the period that holds today.
    /// </summary>
    public List<KpiEntitlementBalance> EntitlementBalances { get; set; } = [];
}

/// <summary>What kind of records the KPIs leave out.</summary>
public enum KpiDataIssueKind
{
    /// <summary>A data set couldn't be read, so none of its records are counted.</summary>
    Unreadable,

    /// <summary>A data set had more rows than are read, so only the first are counted.</summary>
    Truncated,

    /// <summary>Amounts in another currency had no exchange rate to the reporting currency, so they are left out.</summary>
    NoExchangeRate,

    /// <summary>The person may not see the figures of agreements, so no agreement's profitability is shown.</summary>
    NotPermitted,

    /// <summary>Agreements with revenue or a cost in a currency with no exchange rate to the agreement's have no
    /// profitability.</summary>
    NoProfitability,
}

/// <summary>Records the KPIs leave out: of a data set, for <see cref="KpiDataIssueKind.NoExchangeRate"/> how many
/// amounts of which currency, and for <see cref="KpiDataIssueKind.NoProfitability"/> how many agreements.</summary>
public sealed record KpiDataIssue(string Source, string DataSet, KpiDataIssueKind Kind, string Currency = null, int Count = 0);

/// <summary>A person whose time is counted.</summary>
public sealed record KpiStaff(string Id, string WorkRole, long CapacityMinutes);

/// <summary>A Time Tracker stage.</summary>
public sealed record KpiStage(string Id, bool Billable, bool CountsTowardUtilization);

/// <summary>An approved time entry.</summary>
public sealed record KpiTimeEntry(string Id, string Staff, DateOnly Date, string Stage, long Minutes);

/// <summary>An expected time approval.</summary>
public sealed record KpiTimeApproval(string Staff, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly DueDate, DateOnly? SubmittedDate);

/// <summary>
/// A service-level timer of a ticket, met or breached as Service Levels says: <paramref name="Met"/> when it ended
/// without a breach, <paramref name="Breached"/> also while it still runs. <paramref name="ElapsedSeconds"/> is empty
/// until it has a time.
/// </summary>
public sealed record KpiTimer(string Metric, bool Met, bool Breached, long? ElapsedSeconds, DateTime? EndedUtc);

/// <summary>A ticket, with the desk it is on.</summary>
public sealed record KpiTicket(
    string Id,
    string Account,
    string Priority,
    DateTime CreatedUtc,
    DateTime? FirstSolvedUtc,
    int ReopenCount,
    int AgentRepliesBeforeFirstSolve,
    string Status,
    bool SurveySent,
    int? Rating,
    IReadOnlyList<KpiTimer> Timers,
    string Desk = null,
    string DeskName = null)
{
    /// <summary>The status of a ticket that isn't solved or closed.</summary>
    public const string Open = "Open";
}

/// <summary>
/// An agreement with its recurring amount. <paramref name="CancelledOn"/> is the first day it no longer bills: the day
/// it was cancelled, or the day after it expired or was renewed.
/// <paramref name="IsRenewal"/> marks a renewal of an earlier agreement and <paramref name="EndedByRenewal"/> one a
/// renewal replaced, so a renewal is neither new nor churned revenue. <paramref name="End"/> is its last day,
/// <paramref name="Status"/> where it stands (such as <c>Active</c>) and <paramref name="RenewalOf"/> the agreement it
/// renews.
/// </summary>
public sealed record KpiAgreement(
    string Id,
    string Account,
    string Kind,
    DateOnly Start,
    DateOnly? CancelledOn,
    decimal? RecurringAmount,
    KpiFrequency RecurringFrequency,
    bool IsRenewal = false,
    bool EndedByRenewal = false,
    string Number = null,
    string Name = null,
    DateOnly? End = null,
    string Status = null,
    string RenewalOf = null);

/// <summary>How often a recurring amount is billed.</summary>
public enum KpiFrequency
{
    Month,
    Quarter,
    Year,
}

/// <summary>An invoice line: its source (<c>Kind:Id</c>), project and amount.</summary>
public sealed record KpiInvoiceLine(string Source, string Project, decimal Amount);

/// <summary>A payment applied to an invoice.</summary>
public sealed record KpiPayment(DateOnly Date, decimal Amount);

/// <summary>An invoice.</summary>
public sealed record KpiInvoice(string Id, string Account, DateOnly IssueDate, DateOnly DueDate, IReadOnlyList<KpiInvoiceLine> Lines, IReadOnlyList<KpiPayment> Payments);

/// <summary>An approved billable item and the invoice it was posted to, if any.</summary>
public sealed record KpiBillableItem(string Id, string Source, string Account, decimal Amount, DateOnly ApprovedDate, string Invoice);

/// <summary>
/// A project with its budget and progress. <paramref name="ActualCost"/> and <paramref name="Forecast"/> (what it will
/// cost when it is done) are the project's own, as its page shows them.
/// </summary>
public sealed record KpiProject(
    string Id,
    string Account,
    string BillingMethod,
    DateOnly Start,
    decimal ContractValue,
    decimal BudgetCost,
    decimal PercentComplete,
    decimal BaselinePlannedPercent,
    decimal ActualCost = 0,
    decimal? Forecast = null,
    string Name = null);

/// <summary>A change and the day it was implemented or backed out.</summary>
public sealed record KpiChange(string Id, DateOnly? ImplementedOn, bool BackedOut);

/// <summary>A visit of a work order.</summary>
public sealed record KpiVisit(DateOnly Date, string Status)
{
    /// <summary>The status of a visit that didn't happen.</summary>
    public const string Cancelled = "Cancelled";
}

/// <summary>A work order and its visits.</summary>
public sealed record KpiWorkOrder(string Id, DateOnly? CompletedDate, IReadOnlyList<KpiVisit> Visits);

/// <summary>
/// The balance of an entitlement of an agreement in its current period: the allowance, what was used and the share used,
/// in the unit of its kind: minutes for <c>Hours</c>, a count for <c>Incidents</c>, the agreement's currency for
/// <c>Money</c>. The share is of everything available: the allowance, what was carried in and what was bought.
/// </summary>
public sealed record KpiEntitlementBalance(
    string Agreement,
    string Name,
    string Kind,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal? Allowance,
    decimal? Used,
    decimal? UsedPercent);

/// <summary>The health signals of an account.</summary>
public sealed record KpiAccountSignals(string Account, IReadOnlyDictionary<string, decimal> Signals);
