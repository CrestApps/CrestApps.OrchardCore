using CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Keeps the bank debits in YesSql.
/// </summary>
public sealed class BankDebitStore : DocumentCatalog<BankDebit, BankDebitIndex>, IBankDebitStore
{
    private static readonly string[] _openStatuses =
    [
        nameof(BankDebitStatus.Created),
        nameof(BankDebitStatus.Batched),
        nameof(BankDebitStatus.Transmitted),
        nameof(BankDebitStatus.Settling),
    ];

    private static readonly string[] _stoppingFailures =
    [
        nameof(BankDebitFailure.AccountUnusable),
        nameof(BankDebitFailure.AuthorizationRevoked),
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public BankDebitStore(ISession session)
        : base(session)
    {
        CollectionName = BankDebitsConstants.CollectionName;
    }

    /// <inheritdoc />
    protected override bool CheckConcurrency => true;

    /// <inheritdoc />
    public async Task<BankDebit> ReloadAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        if (await FindByIdAsync(id, cancellationToken) is not { } known)
        {
            return null;
        }

        // The session answers with the copy it already has; forgetting it makes the next query read the database.
        Session.Detach(known, CollectionName);

        return await FindByIdAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<BankDebit> FindByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(idempotencyKey);

        return Session.Query<BankDebit, BankDebitIndex>(index => index.IdempotencyKey == idempotencyKey, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<BankDebit> FindOpenAsync(RecordRef source, CancellationToken cancellationToken = default)
    {
        var (kind, id) = (source.Kind, source.Id);

        return Session.Query<BankDebit, BankDebitIndex>(index => index.SourceId == id && index.SourceKind == kind && index.Status.IsIn(_openStatuses), collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BankDebit>> ListStoppingAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(bankAccountId);

        var ofAccount = await Session.Query<BankDebit, BankDebitIndex>(index => index.BankAccountId == bankAccountId && index.ReturnFailure.IsIn(_stoppingFailures), collection: CollectionName)
            .ListAsync(cancellationToken);

        if (string.IsNullOrEmpty(authorizationId))
        {
            return [.. ofAccount];
        }

        var ofAuthorization = await Session.Query<BankDebit, BankDebitIndex>(index => index.AuthorizationId == authorizationId && index.ReturnFailure.IsIn(_stoppingFailures), collection: CollectionName)
            .ListAsync(cancellationToken);

        return [.. ofAccount.Concat(ofAuthorization).DistinctBy(debit => debit.ItemId, StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListOpenIdsAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default)
    {
        var ids = new List<string>();

        if (!string.IsNullOrEmpty(bankAccountId))
        {
            var rows = await Session.QueryIndex<BankDebitIndex>(index => index.BankAccountId == bankAccountId && index.Status.IsIn(_openStatuses), collection: CollectionName).ListAsync(cancellationToken);

            ids.AddRange(rows.Select(row => row.ItemId));
        }

        if (!string.IsNullOrEmpty(authorizationId))
        {
            var rows = await Session.QueryIndex<BankDebitIndex>(index => index.AuthorizationId == authorizationId && index.Status.IsIn(_openStatuses), collection: CollectionName).ListAsync(cancellationToken);

            ids.AddRange(rows.Select(row => row.ItemId));
        }

        return [.. ids.Distinct(StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BankDebit>> ListDueAsync(BankDebitStatus status, DateOnly? day, int take, CancellationToken cancellationToken = default)
    {
        var name = status.ToString();
        var due = Session.Query<BankDebit, BankDebitIndex>(index => index.Status == name, collection: CollectionName);

        if (day is { } last)
        {
            var number = last.DayNumber;

            due = due.Where(index => index.DueDay <= number);
        }

        return [.. await due.OrderBy(index => index.CreatedUtc).ThenBy(index => index.Id).Take(take).ListAsync(cancellationToken)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BankDebit>> ListByFileAsync(string fileId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileId);

        return [.. await Session.Query<BankDebit, BankDebitIndex>(index => index.FileId == fileId, collection: CollectionName).ListAsync(cancellationToken)];
    }

    /// <inheritdoc />
    public async Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(bankAccountId);

        return await Session.QueryIndex<BankDebitIndex>(index => index.BankAccountId == bankAccountId, collection: CollectionName).CountAsync(cancellationToken) > 0;
    }

    /// <inheritdoc />
    public async Task<(int Count, IReadOnlyList<BankDebit> Debits)> ListPageAsync(BankDebitQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var debits = Session.Query<BankDebit, BankDebitIndex>(collection: CollectionName);

        if (query.Status is { } status)
        {
            var name = status.ToString();

            debits = debits.Where(index => index.Status == name);
        }

        if (query.NeedsReview)
        {
            debits = debits.Where(index => index.NeedsReview);
        }

        if (!string.IsNullOrEmpty(query.FileId))
        {
            var fileId = query.FileId;

            debits = debits.Where(index => index.FileId == fileId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();

            debits = debits.Where(index => index.PayerName.Contains(search) || index.Description.Contains(search) || index.TraceNumber == search);
        }

        var count = await debits.CountAsync(cancellationToken);
        var page = await debits.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, [.. page]);
    }
}
