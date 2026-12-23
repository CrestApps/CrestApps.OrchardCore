using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Indexes payment authorizations.
/// </summary>
public sealed class PaymentAuthorizationIndexProvider : IndexProvider<PaymentAuthorization>
{
    // Kept as a time rather than as null, so an authorization without a time to delete it can't match "before now".
    private static readonly DateTime _never = new(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationIndexProvider"/> class.
    /// </summary>
    public PaymentAuthorizationIndexProvider()
    {
        CollectionName = PaymentAuthorizationsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<PaymentAuthorization> context)
        => context.For<PaymentAuthorizationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(authorization => new PaymentAuthorizationIndex
            {
                ItemId = authorization.ItemId,
                PayerKind = PaymentAuthorizationsIndexSchema.Fit(authorization.Payer.Kind, PaymentAuthorizationsIndexSchema.KindLength),
                PayerId = PaymentAuthorizationsIndexSchema.Fit(authorization.Payer.Id, PaymentAuthorizationsIndexSchema.IdLength),
                PayerName = PaymentAuthorizationsIndexSchema.Fit(authorization.PayerName, PaymentAuthorizationsIndexSchema.TextLength),
                Rail = PaymentAuthorizationsIndexSchema.Fit(authorization.Rail, PaymentAuthorizationsIndexSchema.KindLength),
                Last4 = PaymentAuthorizationsIndexSchema.Fit(authorization.Last4, PaymentAuthorizationsIndexSchema.Last4Length),
                SignerName = PaymentAuthorizationsIndexSchema.Fit(authorization.SignerName, PaymentAuthorizationsIndexSchema.TextLength),
                SignerEmail = PaymentAuthorizationsIndexSchema.Fit(authorization.SignerEmail?.ToLowerInvariant(), PaymentAuthorizationsIndexSchema.TextLength),
                SignerUserId = PaymentAuthorizationsIndexSchema.Fit(authorization.SignerUserId, PaymentAuthorizationsIndexSchema.IdLength),
                Status = (int)authorization.Status,
                EndDay = authorization.Scope?.EndDate?.DayNumber ?? int.MaxValue,
                RetainUntilUtc = authorization.RetainUntilUtc ?? _never,
                CreatedUtc = authorization.CreatedUtc,
            });
}
