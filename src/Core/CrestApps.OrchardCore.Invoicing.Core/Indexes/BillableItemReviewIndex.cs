using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Indexes;

/// <summary>
/// Indexes a billable item for billing review: its state, customer, currency, day, source, agreement, project,
/// subject and amount, so the review queue filters and posting finds what to post in SQL.
/// </summary>
public sealed class BillableItemReviewIndex : CrestApps.Core.Data.YesSql.Indexes.CatalogItemIndex
{
    /// <summary>
    /// Gets or sets where the item stands: a <see cref="BillableReviewState"/> name.
    /// </summary>
    public string ReviewState { get; set; }

    public string PartyKind { get; set; }

    public string PartyId { get; set; }

    public string PartyName { get; set; }

    public string Currency { get; set; }

    public DateTime Date { get; set; }

    public string Kind { get; set; }

    public string SourceType { get; set; }

    public string AgreementId { get; set; }

    public string ProjectId { get; set; }

    public string SubjectKind { get; set; }

    public string SubjectId { get; set; }

    public string InvoiceId { get; set; }

    public bool IsBilled { get; set; }

    public decimal Amount { get; set; }

    public DateTime? DeferredUntil { get; set; }

    public DateTime CreatedUtc { get; set; }
}
