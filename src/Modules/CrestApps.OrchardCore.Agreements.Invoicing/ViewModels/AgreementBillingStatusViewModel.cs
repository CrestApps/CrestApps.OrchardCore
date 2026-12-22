using CrestApps.OrchardCore.Agreements.Invoicing.Models;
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
    /// Gets or sets its void invoices whose charges weren't billed again, the latest first.
    /// </summary>
    public IReadOnlyList<Invoice> Voided { get; set; } = [];

    /// <summary>
    /// Gets or sets what isn't billed because it was due before the first day billed.
    /// </summary>
    public IReadOnlyList<AgreementBillingSkipped> Skipped { get; set; } = [];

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
