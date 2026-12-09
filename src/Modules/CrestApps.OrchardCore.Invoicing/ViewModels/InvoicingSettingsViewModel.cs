using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The invoicing settings form.
/// </summary>
public class InvoicingSettingsViewModel
{
    public string DefaultPaymentTermId { get; set; }

    public string DefaultCurrency { get; set; }

    public string DefaultNotes { get; set; }

    /// <summary>
    /// Gets or sets the terms printed on invoices that have none: often how to pay by bank transfer, with the store's
    /// bank account, so the AI tools only say whether it is set.
    /// </summary>
    [SensitiveValue]
    public string DefaultTerms { get; set; }

    public string DefaultFooter { get; set; }

    public bool PricesIncludeTax { get; set; }

    public bool AllowPartialPayment { get; set; }

    public bool IssueOnSend { get; set; }

    public bool AllowFutureIssueDate { get; set; }

    public bool ChronologicalIssueDates { get; set; }

    public decimal? CashRoundingIncrement { get; set; }

    public decimal? ApprovalThreshold { get; set; }

    public int ShareLinkDays { get; set; }

    public int EstimateValidDays { get; set; }

    public IList<SelectListItem> PaymentTerms { get; set; } = [];
}
