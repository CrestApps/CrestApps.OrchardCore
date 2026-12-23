using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The page that asks a payer for an authorization.
/// </summary>
public class RequestPaymentAuthorizationViewModel
{
    /// <summary>
    /// Gets or sets who pays, as <c>Kind:Id</c>.
    /// </summary>
    public string Payer { get; set; }

    /// <summary>
    /// Gets or sets the payment rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the reference of the saved payment method.
    /// </summary>
    public string MethodReference { get; set; }

    /// <summary>
    /// Gets or sets how the method is shown.
    /// </summary>
    public string MethodLabel { get; set; }

    /// <summary>
    /// Gets or sets the last four digits of the method.
    /// </summary>
    public string Last4 { get; set; }

    /// <summary>
    /// Gets or sets who owns the bank account.
    /// </summary>
    public BankAccountHolderType HolderType { get; set; } = BankAccountHolderType.Business;

    /// <summary>
    /// Gets or sets the standard entry class code, or empty for the usual one.
    /// </summary>
    public string StandardEntryClass { get; set; }

    /// <summary>
    /// Gets or sets whether the authorization covers one record, a kind of record, or anything owed.
    /// </summary>
    public PaymentAuthorizationSourceScope SourceScope { get; set; } = PaymentAuthorizationSourceScope.Any;

    /// <summary>
    /// Gets or sets the kind of record covered.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the record chosen of each kind, as <c>Kind:Id</c>. Only the one of <see cref="SourceKind"/> counts.
    /// </summary>
    public IDictionary<string, string> Records { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets how the text names what is covered, or empty to use the name of the record.
    /// </summary>
    public string SourceDescription { get; set; }

    /// <summary>
    /// Gets or sets the most one payment may take.
    /// </summary>
    public decimal? MaxAmount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how often a payment is allowed.
    /// </summary>
    public PaymentAuthorizationFrequency Frequency { get; set; } = PaymentAuthorizationFrequency.Monthly;

    /// <summary>
    /// Gets or sets how many payments one period allows.
    /// </summary>
    public int MaxChargesPerPeriod { get; set; } = 1;

    /// <summary>
    /// Gets or sets the first day, or <see langword="null"/> for today.
    /// </summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>
    /// Gets or sets the last day, or <see langword="null"/> for none.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person who signs, or empty for the payer's billing contact.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the person who signs, or empty for the payer's billing contact.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets a note shown above the text on the signing page.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets whether the link is e-mailed.
    /// </summary>
    public bool SendEmail { get; set; } = true;

    /// <summary>
    /// Gets or sets the payment rails to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> RailOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the kinds of record to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> KindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the currencies to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CurrencyOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
