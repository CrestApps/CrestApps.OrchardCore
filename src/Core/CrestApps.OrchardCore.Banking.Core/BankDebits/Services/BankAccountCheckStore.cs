using CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Keeps the account checks in YesSql.
/// </summary>
public sealed class BankAccountCheckStore : DocumentCatalog<BankAccountCheck, BankAccountCheckIndex>, IBankAccountCheckStore
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankAccountCheckStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public BankAccountCheckStore(ISession session)
        : base(session)
    {
        CollectionName = BankDebitsConstants.CollectionName;
    }

    /// <inheritdoc />
    protected override bool CheckConcurrency => true;

    /// <inheritdoc />
    public async Task<BankAccountCheck> FindLastAsync(string bankAccountId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(bankAccountId);

        if (await ReadLastAsync(bankAccountId, cancellationToken) is not { } known)
        {
            return null;
        }

        Session.Detach(known, CollectionName);

        return await ReadLastAsync(bankAccountId, cancellationToken);
    }

    /// <inheritdoc />
    public Task<int> CountAsync(string accountKey, DateTime sinceUtc, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(accountKey);

        return Session.QueryIndex<BankAccountCheckIndex>(index => index.AccountKey == accountKey && index.CreatedUtc >= sinceUtc, collection: CollectionName).CountAsync(cancellationToken);
    }

    private Task<BankAccountCheck> ReadLastAsync(string bankAccountId, CancellationToken cancellationToken)
        => Session.Query<BankAccountCheck, BankAccountCheckIndex>(index => index.BankAccountId == bankAccountId, collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
