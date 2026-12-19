using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Invoicing.Core;

/// <summary>
/// The permissions of the Invoicing feature. Issuing, voiding, crediting and recording payments change what customers owe,
/// so they are security critical. Each of them lets a user see invoices too (<see cref="ViewInvoices"/> is implied by
/// them), and none implies another. Quoting is not an invoice duty: <see cref="ManageEstimates"/> and
/// <see cref="ApproveEstimateMargins"/> let a user see estimates (<see cref="ViewEstimates"/>), not every customer's
/// invoices.
/// </summary>
public static class InvoicingPermissions
{
    /// <summary>
    /// Create invoices and change and delete drafts.
    /// </summary>
    public static readonly Permission ManageInvoices = new(
        "ManageInvoices",
        LocalizationSource.Create("Create invoices and change drafts", typeof(InvoicingPermissions)));

    /// <summary>
    /// Issue drafts, which numbers them and posts what is owed.
    /// </summary>
    public static readonly Permission IssueInvoices = new(
        "IssueInvoices",
        LocalizationSource.Create("Issue invoices", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Void, write off and reinstate issued invoices.
    /// </summary>
    public static readonly Permission VoidInvoices = new(
        "VoidInvoices",
        LocalizationSource.Create("Void and write off invoices", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Issue credit notes.
    /// </summary>
    public static readonly Permission ManageCreditNotes = new(
        "ManageCreditNotes",
        LocalizationSource.Create("Issue credit notes", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Record payments received outside the site against invoices.
    /// </summary>
    public static readonly Permission RecordInvoicePayments = new(
        "RecordInvoicePayments",
        LocalizationSource.Create("Record invoice payments", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Create, send, revise and cancel estimates, and turn them into draft invoices.
    /// </summary>
    public static readonly Permission ManageEstimates = new(
        "ManageEstimates",
        LocalizationSource.Create("Manage estimates", typeof(InvoicingPermissions)));

    /// <summary>
    /// Create, change, start, pause and cancel recurring plans, which make and issue invoices on their schedule.
    /// </summary>
    public static readonly Permission ManageRecurringInvoices = new(
        "ManageRecurringInvoices",
        LocalizationSource.Create("Manage recurring invoices", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Approve or reject invoices waiting for approval. Approving issues them.
    /// </summary>
    public static readonly Permission ApproveInvoices = new(
        "ApproveInvoices",
        LocalizationSource.Create("Approve invoices", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Approve or reject estimates whose margin or discount crosses a threshold, so they can be sent (plan M10).
    /// </summary>
    public static readonly Permission ApproveEstimateMargins = new(
        "ApproveEstimateMargins",
        LocalizationSource.Create("Approve estimate margins", typeof(InvoicingPermissions)));

    /// <summary>
    /// Post approved billable work onto draft invoices, and reverse posted items before their invoice is issued (plan M17).
    /// </summary>
    public static readonly Permission PostBilling = new(
        "PostBilling",
        LocalizationSource.Create("Post billing to invoices", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Change the price of a billable item in billing review (plan M17).
    /// </summary>
    public static readonly Permission AdjustBillableRates = new(
        "AdjustBillableRates",
        LocalizationSource.Create("Adjust billable rates", typeof(InvoicingPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// See the billing review queue of every customer and approve, adjust (quantity and description), mark non-billable or
    /// defer billable work, and manage the posting rules (plan M17); a rule that posts needs <see cref="PostBilling"/>.
    /// Implied by posting and by adjusting rates.
    /// </summary>
    public static readonly Permission ReviewBilling = new(
        "ReviewBilling",
        LocalizationSource.Create("Review billing", typeof(InvoicingPermissions)),
        [PostBilling, AdjustBillableRates]);

    /// <summary>
    /// See the billing review queue of the accounts the user looks after (their account team names them, plan 16.2,
    /// "my accounts") and approve, adjust, mark non-billable or defer their billable work. <see cref="ReviewBilling"/>
    /// implies it for every customer.
    /// </summary>
    public static readonly Permission ReviewAccountBilling = new(
        "ReviewAccountBilling",
        LocalizationSource.Create("Review billing of the accounts one looks after", typeof(InvoicingPermissions)),
        [ReviewBilling]);

    /// <summary>
    /// Change the invoicing settings.
    /// </summary>
    public static readonly Permission ManageInvoicingSettings = new(
        "ManageInvoicingSettings",
        LocalizationSource.Create("Manage invoicing settings", typeof(InvoicingPermissions)));

    /// <summary>
    /// See every invoice and credit note. Implied by every permission that changes them; not by the estimate
    /// permissions, which see estimates only.
    /// </summary>
    public static readonly Permission ViewInvoices = new(
        "ViewInvoices",
        LocalizationSource.Create("View invoices", typeof(InvoicingPermissions)),
        [ManageInvoices, IssueInvoices, VoidInvoices, ManageCreditNotes, RecordInvoicePayments, ManageRecurringInvoices, ApproveInvoices]);

    /// <summary>
    /// See every estimate: the estimates list, an estimate's page and PDF, and the estimates report data. Implied by
    /// managing estimates, approving their margins and seeing every invoice.
    /// </summary>
    public static readonly Permission ViewEstimates = new(
        "ViewEstimates",
        LocalizationSource.Create("View estimates", typeof(InvoicingPermissions)),
        [ManageEstimates, ApproveEstimateMargins, ViewInvoices]);

    /// <summary>
    /// See the invoices billed to the accounts the user looks after: those whose account team names them as the account
    /// manager or one of the team (plan 16.2, "my accounts"). <see cref="ViewInvoices"/> implies it for every invoice.
    /// </summary>
    public static readonly Permission ViewAccountInvoices = new(
        "ViewAccountInvoices",
        LocalizationSource.Create("View invoices of the accounts one looks after", typeof(InvoicingPermissions)),
        [ViewInvoices]);

    /// <summary>
    /// See the invoices billed to the signed-in user and to the parties they have billing access to.
    /// </summary>
    public static readonly Permission ViewOwnInvoices = new(
        "ViewOwnInvoices",
        LocalizationSource.Create("View own invoices", typeof(InvoicingPermissions)));

    /// <summary>
    /// Every permission, in the order they are listed.
    /// </summary>
    public static IReadOnlyList<Permission> All { get; } =
    [
        ViewInvoices,
        ViewEstimates,
        ManageInvoices,
        IssueInvoices,
        VoidInvoices,
        ManageCreditNotes,
        RecordInvoicePayments,
        ManageEstimates,
        ManageRecurringInvoices,
        ApproveInvoices,
        ApproveEstimateMargins,
        ReviewBilling,
        ReviewAccountBilling,
        PostBilling,
        AdjustBillableRates,
        ManageInvoicingSettings,
        ViewOwnInvoices,
        ViewAccountInvoices,
    ];
}
