using CrestApps.Core.Models;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// A charge to bill a customer on a later invoice, entered by staff or a system: an expense passed on with a markup,
/// work done, a fee. It stays unbilled until an invoice line bills it, and is let go again if that invoice is voided or
/// deleted, or the line is taken off or credited.
/// </summary>
public sealed class BillableItem : CatalogItem
{
    /// <summary>
    /// Gets or sets who it is billed to.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the customer's name, kept for lists.
    /// </summary>
    public string PartyName { get; set; }

    /// <summary>
    /// Gets or sets what it is: <see cref="DocumentLineKind.Expense"/>, <see cref="DocumentLineKind.Time"/>,
    /// <see cref="DocumentLineKind.Service"/>, <see cref="DocumentLineKind.Item"/> or <see cref="DocumentLineKind.Fee"/>.
    /// </summary>
    public DocumentLineKind Kind { get; set; } = DocumentLineKind.Expense;

    /// <summary>
    /// Gets or sets the day it was incurred, in the site's time zone.
    /// </summary>
    public DateOnly Date { get; set; }

    public string Description { get; set; }

    public decimal Quantity { get; set; } = 1m;

    public string Unit { get; set; }

    /// <summary>
    /// Gets or sets what it cost the business, each.
    /// </summary>
    public decimal UnitCost { get; set; }

    /// <summary>
    /// Gets or sets the percent added to the cost to bill it, such as 10 for an expense passed on at cost plus 10%.
    /// </summary>
    public decimal MarkupPercent { get; set; }

    public string Currency { get; set; }

    public string TaxCategoryCode { get; set; }

    /// <summary>
    /// Gets or sets the invoice that bills it, while one does.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Gets or sets the line of <see cref="InvoiceId"/> that bills it.
    /// </summary>
    public string InvoiceLineId { get; set; }

    /// <summary>
    /// Gets or sets what made it in another system, with <see cref="SourceId"/>.
    /// </summary>
    public string SourceType { get; set; }

    public string SourceId { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets where the item stands in billing review: waiting, approved to post, not billed, deferred,
    /// or posted to an invoice. An item an invoice bills reads as <see cref="BillableReviewState.Posted"/> whatever is
    /// kept here (<see cref="EffectiveReviewState"/>).
    /// </summary>
    public BillableReviewState ReviewState { get; set; }

    /// <summary>
    /// Gets or sets what billing review did to the item, oldest first: each action, who took it, why, and the item's
    /// quantity, price, description and state before and after.
    /// </summary>
    public List<BillableItemAdjustment> Adjustments { get; set; } = [];

    /// <summary>
    /// Gets or sets the record the work or cost was for, such as the ticket, project task or work order, when known.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the agreement the item is billed under, when any, such as the agreement time was charged to.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the project the work or cost was for, when any.
    /// </summary>
    public string ProjectId { get; set; }

    /// <summary>
    /// Gets or sets the price a reviewer set for each, in place of the cost plus the markup; <see langword="null"/> when
    /// it was never adjusted.
    /// </summary>
    public decimal? PriceOverride { get; set; }

    /// <summary>
    /// Gets or sets the day a deferred item comes back to the review queue; <see langword="null"/> to keep it deferred
    /// until a reviewer takes it back.
    /// </summary>
    public DateOnly? DeferredUntil { get; set; }

    /// <summary>
    /// Gets the price billed for each: the price a reviewer set, else the cost plus the markup, rounded to the minor unit
    /// of <see cref="Currency"/>.
    /// </summary>
    public decimal UnitPrice
        => PriceOverride ?? CurrencyScale.Round(UnitCost * (1m + (MarkupPercent / 100m)), Currency);

    /// <summary>
    /// Gets what the item comes to: the quantity at the price, rounded to the minor unit of <see cref="Currency"/>.
    /// </summary>
    public decimal Amount
        => CurrencyScale.Round(Quantity * UnitPrice, Currency);

    /// <summary>
    /// Gets where the item stands in review: <see cref="BillableReviewState.Posted"/> while an invoice bills it, else
    /// <see cref="ReviewState"/> (a posted item an invoice let go is approved again).
    /// </summary>
    public BillableReviewState EffectiveReviewState
        => IsBilled ? BillableReviewState.Posted : ReviewState == BillableReviewState.Posted ? BillableReviewState.Approved : ReviewState;

    /// <summary>
    /// Gets whether an invoice bills it.
    /// </summary>
    public bool IsBilled
        => !string.IsNullOrEmpty(InvoiceId);
}
