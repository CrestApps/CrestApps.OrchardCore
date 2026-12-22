using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Indexes the charges counted against authorizations.
/// </summary>
public sealed class PaymentAuthorizationUseIndexProvider : IndexProvider<PaymentAuthorizationUse>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationUseIndexProvider"/> class.
    /// </summary>
    public PaymentAuthorizationUseIndexProvider()
    {
        CollectionName = PaymentAuthorizationsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<PaymentAuthorizationUse> context)
        => context.For<PaymentAuthorizationUseIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(use => new PaymentAuthorizationUseIndex
            {
                ItemId = use.ItemId,
                AuthorizationId = use.AuthorizationId,
                ChargeKey = use.ChargeKey,
                Day = use.Day.DayNumber,
            });
}
