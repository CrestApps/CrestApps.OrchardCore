namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// The kinds of office work.
/// </summary>
public static class TaskFamilies
{
    /// <summary>
    /// Billing what a month owes.
    /// </summary>
    public const string Billing = "billing";

    /// <summary>
    /// Chasing overdue invoices and recording payments.
    /// </summary>
    public const string Collections = "collections";

    /// <summary>
    /// Preparing and explaining pay runs.
    /// </summary>
    public const string Payroll = "payroll";

    /// <summary>
    /// Answering and sorting tickets.
    /// </summary>
    public const string Tickets = "tickets";

    /// <summary>
    /// Ordering and receiving stock.
    /// </summary>
    public const string Stock = "stock";

    /// <summary>
    /// Refunds and returns.
    /// </summary>
    public const string Refunds = "refunds";

    /// <summary>
    /// Booking and moving appointments and shifts.
    /// </summary>
    public const string Scheduling = "scheduling";

    /// <summary>
    /// Following up leads.
    /// </summary>
    public const string Leads = "leads";

    /// <summary>
    /// Courses and required training.
    /// </summary>
    public const string Training = "training";

    /// <summary>
    /// Answering questions from reports.
    /// </summary>
    public const string Reports = "reports";

    /// <summary>
    /// Work that touches several areas.
    /// </summary>
    public const string SeveralAreas = "several-areas";

    /// <summary>
    /// Gets every family.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [Billing, Collections, Payroll, Tickets, Stock, Refunds, Scheduling, Leads, Training, Reports, SeveralAreas];
}
