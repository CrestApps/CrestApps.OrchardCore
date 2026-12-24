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
    /// Gets or sets where the item stands in billing review (plan M17): waiting, approved to post, not billed, deferred,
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
    /// Gets or sets the first day of the period an item bills in total, such as the month of an agreement's overage;
    /// <see langword="null"/> for an item of one day.
    /// </summary>
    public DateOnly? PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period the item bills in total.
    /// </summary>
    public DateOnly? PeriodEnd { get; set; }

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

/// <summary>
/// Where a billable item stands in billing review (plan M17).
/// </summary>
public enum BillableReviewState
{
    /// <summary>
    /// Waiting for a reviewer.
    /// </summary>
    Pending,

    /// <summary>
    /// Approved: the next posting puts it on a draft invoice.
    /// </summary>
    Approved,

    /// <summary>
    /// Not billed: a reviewer, or a rule of billing review, took it off the bill.
    /// </summary>
    NonBillable,

    /// <summary>
    /// Left for a later bill.
    /// </summary>
    Deferred,

    /// <summary>
    /// On a draft or issued invoice.
    /// </summary>
    Posted,
}

/// <summary>
/// One thing billing review did to a billable item, kept on it so adjustments are audited with what they changed.
/// </summary>
public sealed class BillableItemAdjustment
{
    /// <summary>
    /// Gets or sets what was done, one of <see cref="BillableReviewActions"/>.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets when, in UTC.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who did it, or <see langword="null"/> for billing review itself (a rule).
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the name of who did it, kept for the history.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the item before.
    /// </summary>
    public BillableItemValues Before { get; set; }

    /// <summary>
    /// Gets or sets the item after.
    /// </summary>
    public BillableItemValues After { get; set; }
}

/// <summary>
/// What a reviewer sees and changes of a billable item, before or after an adjustment.
/// </summary>
public sealed class BillableItemValues
{
    /// <summary>
    /// Gets or sets the quantity.
    /// </summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Gets or sets the price of each.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the review state.
    /// </summary>
    public BillableReviewState State { get; set; }

    /// <summary>
    /// Takes the values of an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>Its values.</returns>
    public static BillableItemValues Of(BillableItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new BillableItemValues
        {
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice,
            Description = item.Description,
            State = item.EffectiveReviewState,
        };
    }
}

/// <summary>
/// The actions billing review records on a billable item.
/// </summary>
public static class BillableReviewActions
{
    /// <summary>
    /// Approved for the next posting.
    /// </summary>
    public const string Approve = "Approve";

    /// <summary>
    /// The quantity, price or description changed.
    /// </summary>
    public const string Adjust = "Adjust";

    /// <summary>
    /// Taken off the bill.
    /// </summary>
    public const string NonBillable = "NonBillable";

    /// <summary>
    /// Left for a later bill.
    /// </summary>
    public const string Defer = "Defer";

    /// <summary>
    /// Back to waiting for a reviewer.
    /// </summary>
    public const string Reopen = "Reopen";

    /// <summary>
    /// Put on a draft invoice.
    /// </summary>
    public const string Post = "Post";

    /// <summary>
    /// Taken off its draft invoice before the invoice was issued.
    /// </summary>
    public const string Reverse = "Reverse";
}

/// <summary>
/// Something a billable source offers to put on an invoice.
/// </summary>
public sealed class BillableCandidate
{
    /// <summary>
    /// Gets or sets the source's type, such as <c>charges</c> or <c>time</c>.
    /// </summary>
    public string Source { get; set; }

    public string Id { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets when the work started, in UTC, for whoever counts its day in another time zone than
    /// <see cref="Date"/>; <see langword="null"/> when only the day is known.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the entry it was cut from, when it is a piece of one; <see langword="null"/> otherwise.
    /// </summary>
    public string OriginId { get; set; }

    /// <summary>
    /// Gets or sets when the work was logged, or when an invoice that billed it last let it go, in UTC, for whoever counts
    /// work only for so long after it was done; <see langword="null"/> when it isn't known.
    /// </summary>
    public DateTime? LoggedUtc { get; set; }

    public DocumentLineKind Kind { get; set; }

    public string Description { get; set; }

    public decimal Quantity { get; set; }

    public string Unit { get; set; }

    public decimal UnitPrice { get; set; }

    public string Currency { get; set; }

    public string TaxCategoryCode { get; set; }

    /// <summary>
    /// Gets or sets the record the work was charged to, such as an agreement whose hours it uses, so a feature that bills
    /// that record can say it is covered (<see cref="Services.IBillableCoverage"/>); empty when there is none.
    /// </summary>
    public RecordRef ChargedTo { get; set; }
}

/// <summary>
/// What billable work to list.
/// </summary>
public sealed class BillableQuery
{
    /// <summary>
    /// Gets or sets the customer the charges are for.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the currency of the invoice; a charge in another currency is not offered.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets whose time to list (the time source).
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the first day, in the site's time zone.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets the last day, in the site's time zone.
    /// </summary>
    public DateOnly? Through { get; set; }

    /// <summary>
    /// Gets or sets the hourly rate the time is billed at (the time source).
    /// </summary>
    public decimal? HourlyRate { get; set; }
}
