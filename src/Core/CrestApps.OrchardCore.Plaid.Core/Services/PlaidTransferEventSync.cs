using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Plaid.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// Keeps the id of the last Plaid transfer event the site applied.
/// </summary>
internal interface IPlaidTransferCursorStore
{
    /// <summary>
    /// Reads the id of the last event applied.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The id, or 0.</returns>
    Task<long> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the id of the last event applied.
    /// </summary>
    /// <param name="lastEventId">The id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task SaveAsync(long lastEventId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The id of the last Plaid transfer event the site applied, kept in the <see cref="PlaidConstants.CollectionName"/>
/// collection.
/// </summary>
internal sealed class PlaidTransferSyncState
{
    /// <summary>
    /// Gets or sets the YesSql document id.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the largest event id applied.
    /// </summary>
    public long LastEventId { get; set; }
}

/// <summary>
/// The YesSql <see cref="IPlaidTransferCursorStore"/>: one <see cref="PlaidTransferSyncState"/> document.
/// </summary>
internal sealed class PlaidTransferCursorStore : IPlaidTransferCursorStore
{
    private readonly ISession _session;
    private PlaidTransferSyncState _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaidTransferCursorStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public PlaidTransferCursorStore(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc />
    public async Task<long> GetAsync(CancellationToken cancellationToken = default)
        => (await LoadAsync(cancellationToken)).LastEventId;

    /// <inheritdoc />
    public async Task SaveAsync(long lastEventId, CancellationToken cancellationToken = default)
    {
        var state = await LoadAsync(cancellationToken);

        state.LastEventId = lastEventId;
        await _session.SaveAsync(state, collection: PlaidConstants.CollectionName, cancellationToken: cancellationToken);
    }

    private async Task<PlaidTransferSyncState> LoadAsync(CancellationToken cancellationToken)
        => _state ??= await _session.Query<PlaidTransferSyncState>(collection: PlaidConstants.CollectionName).FirstOrDefaultAsync(cancellationToken)
            ?? new PlaidTransferSyncState();
}

/// <summary>
/// Reads Plaid's transfer events (<c>/transfer/event/sync</c>) after the last one applied and moves the disbursements
/// Plaid Transfer sent: settled, returned with the bank's return code, failed or cancelled. A batch whose disbursements
/// are all closed is settled. Called on Plaid's <c>TRANSFER_EVENTS_UPDATE</c> webhook and on a timer, so a missed
/// webhook only delays the update. Applying an event twice does nothing more.
/// </summary>
internal sealed class PlaidTransferEventSync
{
    private const int PageSize = 500;
    private const int MaxPages = 20;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly PlaidClient _client;
    private readonly IPlaidCredentialsProvider _credentialsProvider;
    private readonly IDisbursementManager _disbursements;
    private readonly IDisbursementBatchManager _batches;
    private readonly IDisbursementService _disbursementService;
    private readonly IDistributedLock _locks;
    private readonly IPlaidTransferCursorStore _cursor;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaidTransferEventSync"/> class.
    /// </summary>
    /// <param name="client">The Plaid client.</param>
    /// <param name="credentialsProvider">The tenant's Plaid credentials.</param>
    /// <param name="disbursements">The disbursements.</param>
    /// <param name="batches">The disbursement batches.</param>
    /// <param name="disbursementService">The disbursement rules.</param>
    /// <param name="locks">The distributed lock, so one sync runs at a time.</param>
    /// <param name="cursor">The id of the last event applied.</param>
    /// <param name="logger">The logger.</param>
    public PlaidTransferEventSync(
        PlaidClient client,
        IPlaidCredentialsProvider credentialsProvider,
        IDisbursementManager disbursements,
        IDisbursementBatchManager batches,
        IDisbursementService disbursementService,
        IDistributedLock locks,
        IPlaidTransferCursorStore cursor,
        ILogger<PlaidTransferEventSync> logger)
    {
        _client = client;
        _credentialsProvider = credentialsProvider;
        _disbursements = disbursements;
        _batches = batches;
        _disbursementService = disbursementService;
        _locks = locks;
        _cursor = cursor;
        _logger = logger;
    }

    /// <summary>
    /// Applies the new transfer events.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many disbursements moved.</returns>
    public async Task<int> SyncAsync(CancellationToken cancellationToken = default)
    {
        var credentials = await _credentialsProvider.GetAsync(cancellationToken);

        if (credentials is null)
        {
            return 0;
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync("Plaid:TransferEvents", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // Another sync is running and reads these events too.
            return 0;
        }

        await using (locker)
        {
            var lastEventId = await _cursor.GetAsync(cancellationToken);
            var moved = 0;
            var batchIds = new HashSet<string>(StringComparer.Ordinal);

            for (var page = 0; page < MaxPages; page++)
            {
                var response = await _client.SyncTransferEventsAsync(credentials, lastEventId, PageSize, cancellationToken);
                var events = response?.TransferEvents ?? [];

                foreach (var transferEvent in events.OrderBy(entry => entry.EventId))
                {
                    var disbursement = await ApplyAsync(transferEvent, cancellationToken);

                    if (disbursement is not null)
                    {
                        moved++;

                        if (!string.IsNullOrEmpty(disbursement.BatchId))
                        {
                            batchIds.Add(disbursement.BatchId);
                        }
                    }

                    lastEventId = Math.Max(lastEventId, transferEvent.EventId);
                }

                if (events.Count == 0 || (response.HasMore is not true && events.Count < PageSize))
                {
                    break;
                }
            }

            await _cursor.SaveAsync(lastEventId, cancellationToken);

            foreach (var batchId in batchIds)
            {
                await SettleIfClosedAsync(batchId, cancellationToken);
            }

            return moved;
        }
    }

    private async Task<Disbursement> ApplyAsync(PlaidTransferEvent transferEvent, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(transferEvent.TransferId) || !string.Equals(transferEvent.TransferType, "credit", StringComparison.Ordinal))
        {
            return null;
        }

        var disbursement = await _disbursements.FindByTraceNumberAsync(transferEvent.TransferId, cancellationToken);

        if (disbursement is null || !string.Equals(disbursement.Provider, PlaidConstants.TransferProviderName, StringComparison.Ordinal))
        {
            return null;
        }

        var code = transferEvent.FailureReason?.Code;
        var reason = transferEvent.FailureReason?.Description;

        var applied = transferEvent.EventType switch
        {
            "settled" or "funds_available" when disbursement.Status == DisbursementStatus.Submitted
                => await _disbursementService.MarkSettledAsync(disbursement, cancellationToken),
            "returned" when disbursement.Status is DisbursementStatus.Submitted or DisbursementStatus.Settled
                => await _disbursementService.MarkClosedAsync(disbursement, DisbursementStatus.Returned, code, reason ?? "Returned by the bank.", cancellationToken),
            "failed" when disbursement.Status == DisbursementStatus.Submitted
                => await _disbursementService.MarkClosedAsync(disbursement, DisbursementStatus.Failed, code, reason ?? "Plaid could not send the transfer.", cancellationToken),
            "cancelled" when disbursement.Status == DisbursementStatus.Submitted
                => await _disbursementService.MarkClosedAsync(disbursement, DisbursementStatus.Canceled, code, reason ?? "The transfer was cancelled at Plaid.", cancellationToken),
            _ => false,
        };

        if (applied && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Plaid transfer event {EventId} ({EventType}) moved disbursement {DisbursementId}.", transferEvent.EventId, transferEvent.EventType, disbursement.ItemId);
        }

        return applied ? disbursement : null;
    }

    private async Task SettleIfClosedAsync(string batchId, CancellationToken cancellationToken)
    {
        var batch = await _batches.FindByIdAsync(batchId, cancellationToken);

        if (batch is null || batch.Status != DisbursementBatchStatus.Released)
        {
            return;
        }

        var open = (await _disbursements.ListAsync(batch.DisbursementIds, cancellationToken))
            .Any(entry => entry.BatchId == batch.ItemId && entry.Status is DisbursementStatus.Submitted or DisbursementStatus.Batched);

        if (!open)
        {
            // Nothing is left in flight, so settling the batch moves no disbursement: it only closes the batch.
            await _disbursementService.SettleBatchAsync(batch, cancellationToken);
        }
    }
}
