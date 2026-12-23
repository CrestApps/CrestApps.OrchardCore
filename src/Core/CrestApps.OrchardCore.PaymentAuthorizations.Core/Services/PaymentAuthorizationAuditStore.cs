using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Keeps the audit entries of deleted authorizations.
/// </summary>
public sealed class PaymentAuthorizationAuditStore : DocumentCatalog<PaymentAuthorizationAuditEntry, PaymentAuthorizationAuditIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationAuditStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public PaymentAuthorizationAuditStore(ISession session)
        : base(session)
    {
        CollectionName = PaymentAuthorizationsConstants.CollectionName;
    }

    /// <summary>
    /// Finds what stays of an authorization.
    /// </summary>
    /// <param name="authorizationId">The id the authorization had.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public Task<PaymentAuthorizationAuditEntry> FindForAuthorizationAsync(string authorizationId, CancellationToken cancellationToken = default)
        => Session.Query<PaymentAuthorizationAuditEntry, PaymentAuthorizationAuditIndex>(index => index.AuthorizationId == authorizationId, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
}
