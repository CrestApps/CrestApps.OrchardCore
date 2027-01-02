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
