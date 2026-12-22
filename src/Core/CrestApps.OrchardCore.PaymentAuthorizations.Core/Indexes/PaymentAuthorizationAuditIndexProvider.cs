using CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Indexes the audit entries of deleted authorizations.
/// </summary>
public sealed class PaymentAuthorizationAuditIndexProvider : IndexProvider<PaymentAuthorizationAuditEntry>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationAuditIndexProvider"/> class.
    /// </summary>
    public PaymentAuthorizationAuditIndexProvider()
    {
        CollectionName = PaymentAuthorizationsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<PaymentAuthorizationAuditEntry> context)
        => context.For<PaymentAuthorizationAuditIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PaymentAuthorizationAuditIndex
            {
                ItemId = entry.ItemId,
                AuthorizationId = entry.AuthorizationId,
                DeletedUtc = entry.DeletedUtc,
            });
}
