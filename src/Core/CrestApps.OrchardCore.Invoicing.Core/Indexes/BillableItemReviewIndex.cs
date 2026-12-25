using CrestApps.OrchardCore.Invoicing.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Invoicing.Core.Indexes;

/// <summary>
/// Indexes a billable item for billing review (plan M17): its state, customer, currency, day, source, agreement, project,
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

/// <summary>
/// Maps <see cref="BillableItem"/> to <see cref="BillableItemReviewIndex"/>.
/// </summary>
public sealed class BillableItemReviewIndexProvider : IndexProvider<BillableItem>
{
    /// <summary>
    /// The longest kind of record kept in the index.
    /// </summary>
    public const int KindLength = 64;

    public BillableItemReviewIndexProvider()
    {
        CollectionName = InvoicingConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<BillableItem> context)
    {
        context
            .For<BillableItemReviewIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new BillableItemReviewIndex
            {
                ItemId = item.ItemId,
                ReviewState = item.EffectiveReviewState.ToString(),
                PartyKind = item.Party.IsEmpty ? null : item.Party.Kind,
                PartyId = item.Party.IsEmpty ? null : item.Party.Id,
                PartyName = Truncate(item.PartyName, InvoiceIndexProvider.TextLength),
                Currency = item.Currency,
                Date = item.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Kind = item.Kind.ToString(),
                SourceType = Truncate(item.SourceType, KindLength),
                AgreementId = Truncate(item.AgreementId, InvoiceIndexProvider.PartyIdLength),
                ProjectId = Truncate(item.ProjectId, InvoiceIndexProvider.PartyIdLength),
                SubjectKind = item.Subject.IsEmpty ? null : Truncate(item.Subject.Kind, KindLength),
                SubjectId = item.Subject.IsEmpty ? null : Truncate(item.Subject.Id, InvoiceIndexProvider.PartyIdLength),
                InvoiceId = item.InvoiceId,
                IsBilled = item.IsBilled,
                Amount = item.Amount,
                DeferredUntil = item.DeferredUntil?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                CreatedUtc = item.CreatedUtc,
            });
    }

    private static string Truncate(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];
}
