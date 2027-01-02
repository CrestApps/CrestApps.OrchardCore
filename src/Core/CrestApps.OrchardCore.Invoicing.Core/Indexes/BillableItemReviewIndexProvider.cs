using CrestApps.OrchardCore.Invoicing.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Invoicing.Core.Indexes;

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
