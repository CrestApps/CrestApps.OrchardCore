using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;

/// <summary>
/// How the billing of an agreement stands, on its editor.
/// </summary>
public class AgreementBillingStatusViewModel
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets whether it is collected by hand because it got another account to bill.
    /// </summary>
    public bool IsAccountChanged { get; set; }

    /// <summary>
    /// Gets or sets how it is collected.
    /// </summary>
    public AgreementCollectionMode CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day billed.
    /// </summary>
    public DateOnly BillFrom { get; set; }

    /// <summary>
    /// Gets or sets its recurring plans.
    /// </summary>
    public IReadOnlyList<AgreementBillingPlanViewModel> Plans { get; set; } = [];

    /// <summary>
    /// Gets or sets the day of its next recurring invoice.
    /// </summary>
    public DateOnly? NextInvoiceDate { get; set; }

    /// <summary>
    /// Gets or sets its last invoices, the latest first.
    /// </summary>
    public IReadOnlyList<Invoice> Invoices { get; set; } = [];

    /// <summary>
    /// Gets or sets the open invoices that bill another account than the agreement now has, the latest first. They are
    /// collected by hand.
    /// </summary>
    public IReadOnlyList<Invoice> OtherAccountInvoices { get; set; } = [];

    /// <summary>
    /// Gets or sets the open invoices that aren't charged while their payment reminders are paused, the latest first.
    /// </summary>
    public IReadOnlyList<Invoice> PausedInvoices { get; set; } = [];

    /// <summary>
    /// Gets or sets the renewal that isn't active yet and for whose days time was logged, or <see langword="null"/>.
    /// </summary>
    public Agreement PendingRenewal { get; set; }

    /// <summary>
    /// Gets or sets the hours logged for the days of <see cref="PendingRenewal"/>.
    /// </summary>
    public decimal WaitingHours { get; set; }

    /// <summary>
    /// Gets or sets its void invoices whose charges weren't billed again, the latest first.
    /// </summary>
    public IReadOnlyList<Invoice> Voided { get; set; } = [];

    /// <summary>
    /// Gets or sets what the agreement comes to and isn't billed, and why.
    /// </summary>
    public IReadOnlyList<AgreementBillingSkipped> Skipped { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the agreement's terms can still change, so an overage rate can still be given to it. They can't
    /// once it was renewed or canceled.
    /// </summary>
    public bool CanAmend { get; set; }

    /// <summary>
    /// Gets or sets whether an invoice is overdue.
    /// </summary>
    public bool IsOverdue { get; set; }

    /// <summary>
    /// Gets or sets why something isn't billed.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets whether it is charged automatically and its account has nothing to charge.
    /// </summary>
    public bool IsPaymentMethodMissing { get; set; }

    /// <summary>
    /// Gets or sets whether the site keeps payment methods at all.
    /// </summary>
    public bool KeepsPaymentMethods { get; set; }

    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets whether the user may open recurring plans.
    /// </summary>
    public bool CanOpenPlans { get; set; }

    /// <summary>
    /// Gets or sets whether the user may bill what is due now.
    /// </summary>
    public bool CanBill { get; set; }
}
