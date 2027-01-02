using System.Security.Claims;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Disbursements.Core.Services;

/// <summary>
/// The default <see cref="IDisbursementService"/>.
/// </summary>
public sealed class DisbursementService : IDisbursementService
{
    private const int SettleBatchSize = 50;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    // The width of the index columns the name is stored in.
    private const int MaxPayeeNameLength = 255;

    private readonly IDisbursementManager _manager;
    private readonly IDisbursementBatchManager _batches;
    private readonly IDisbursementBatchStore _batchStore;
    private readonly IDisbursementFileStore _files;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IEnumerable<IDisbursementObserver> _observers;
    private readonly IEnumerable<IDisbursementBatchObserver> _batchObservers;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDistributedLock _locks;
    private readonly IDisbursementCommitter _committer;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisbursementService"/> class.
    /// </summary>
    /// <param name="manager">The disbursements.</param>
    /// <param name="batches">The batches.</param>
    /// <param name="batchStore">The batch store.</param>
    /// <param name="files">The batch files.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="providers">The providers.</param>
    /// <param name="observers">The observers of changes.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for who made a change.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="batchObservers">The observers of batch changes.</param>
    public DisbursementService(
        IDisbursementManager manager,
        IDisbursementBatchManager batches,
        IDisbursementBatchStore batchStore,
        IDisbursementFileStore files,
        IBankAccountManager bankAccounts,
        IEnumerable<IDisbursementProvider> providers,
        IEnumerable<IDisbursementObserver> observers,
        IHttpContextAccessor httpContextAccessor,
        IDistributedLock locks,
        IDisbursementCommitter committer,
        ILocalClock localClock,
        IClock clock,
        ILogger<DisbursementService> logger,
        IStringLocalizer<DisbursementService> stringLocalizer,
        IEnumerable<IDisbursementBatchObserver> batchObservers = null)
    {
        _manager = manager;
        _batches = batches;
        _batchStore = batchStore;
        _files = files;
        _bankAccounts = bankAccounts;
        Providers = providers.ToArray();
        _observers = observers;
        _batchObservers = batchObservers ?? [];
        _httpContextAccessor = httpContextAccessor;
        _locks = locks;
        _committer = committer;
        _localClock = localClock;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public IReadOnlyList<IDisbursementProvider> Providers { get; }

    /// <inheritdoc />
    public async Task<DisbursementResult> CreateAsync(DisbursementRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var key = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? (string.IsNullOrEmpty(request.SourceKind) || string.IsNullOrEmpty(request.SourceId)
                ? null
                : string.Join(':', request.SourceKind, request.SourceId, request.Method, request.DestinationBankAccountId))
            : request.IdempotencyKey.Trim();

        if (key is null)
        {
            return new DisbursementResult { Errors = [S["Give the record the disbursement pays, or a key that identifies it."]] };
        }

        // One request at a time per key, from the read to the commit, so two at once never both create.
        var (locker, locked) = await _locks.TryAcquireLockAsync("Disbursements:Key:" + key, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new DisbursementResult { Errors = [S["Another request is recording this disbursement. Try again in a moment."]] };
        }

        await using (locker)
        {
            // Asking twice gives the same disbursement, so a retried pay run never pays twice.
            if (await _manager.FindByIdempotencyKeyAsync(key, cancellationToken) is { } existing)
            {
                return Repeat(existing, request);
            }

            var result = await CreateNewAsync(request, key, cancellationToken);

            if (result.Succeeded)
            {
                await _committer.CommitAsync(cancellationToken);
            }

            return result;
        }
    }

    // The same key again: the same disbursement when it asks for the same payment, a refusal otherwise.
    private DisbursementResult Repeat(Disbursement existing, DisbursementRequest request)
    {
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? existing.Currency : request.Currency.Trim();
        var same = existing.Payee == request.Payee
            && existing.Amount == CurrencyScale.Round(request.Amount, existing.Currency)
            && string.Equals(existing.Currency, currency, StringComparison.OrdinalIgnoreCase)
            && string.Equals(existing.Method, request.Method, StringComparison.Ordinal)
            && string.Equals(existing.DestinationBankAccountId ?? string.Empty, request.DestinationBankAccountId ?? string.Empty, StringComparison.Ordinal);

        if (!same)
        {
            return new DisbursementResult { Disbursement = existing, Errors = [S["The key was already used for a different disbursement: another payee, amount, method or destination."]] };
        }

        if (existing.Status is DisbursementStatus.Failed or DisbursementStatus.Canceled or DisbursementStatus.Returned or DisbursementStatus.Reversed)
        {
            return new DisbursementResult { Disbursement = existing, Errors = [S["The disbursement of this key is {0}. A new attempt needs a new key.", existing.Status.ToString()]] };
        }

        return new DisbursementResult { Disbursement = existing, AlreadyExisted = true };
    }

    private async Task<DisbursementResult> CreateNewAsync(DisbursementRequest request, string key, CancellationToken cancellationToken)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.Method) || !Providers.Any(provider => provider.Method == request.Method))
        {
            errors.Add(S["Choose how the money is sent."]);
        }

        if (string.IsNullOrWhiteSpace(request.PayeeName))
        {
            errors.Add(S["Enter who is paid."]);
        }
        else if (request.PayeeName.Trim().Length > MaxPayeeNameLength)
        {
            errors.Add(S["The name of who is paid can have {0} characters at most.", MaxPayeeNameLength]);
        }

        if (request.IsPrenote)
        {
            if (request.Amount != 0)
            {
                errors.Add(S["A test entry (prenote) carries no amount."]);
            }
        }
        else if (request.Amount <= 0)
        {
            errors.Add(S["The amount must be more than zero."]);
        }
        else if (AccountCheckAmounts.AreHidden(request.SourceKind) && request.Amount >= DisbursementsConstants.AccountCheckAmountLimit)
        {
            errors.Add(S["A deposit that checks a bank account must be less than one dollar."]);
        }

        var currency = request.Currency;
        var checksAccount = request.IsPrenote || AccountCheckAmounts.AreHidden(request.SourceKind);
        var sendsToBankAccount = request.Method == DisbursementsConstants.Methods.Ach || Providers.Any(provider => provider.Method == request.Method && provider.SendsToBankAccounts);
        var needsSource = sendsToBankAccount || request.Method == DisbursementsConstants.Methods.Check;
        BankAccount source = null;

        if (!string.IsNullOrEmpty(request.SourceBankAccountId))
        {
            source = await _bankAccounts.FindByIdAsync(request.SourceBankAccountId, cancellationToken);
        }

        if (source is null)
        {
            if (needsSource)
            {
                errors.Add(S["Choose the business's bank account the money leaves from."]);
            }
        }
        else
        {
            if (!source.Owner.IsEmpty)
            {
                errors.Add(S["Money leaves only from the business's own bank accounts."]);
            }

            if (source.Status is BankAccountStatus.Closed or BankAccountStatus.Failed)
            {
                errors.Add(S["The bank account the money leaves from is closed or failed."]);
            }

            if (needsSource && !BankAccountNumbers.HasNumbers(source))
            {
                errors.Add(S["The bank account the money leaves from has no routing or account number."]);
            }

            // A bank file moves money only between deposit accounts, and checks are drawn only on them.
            if (needsSource && !BankAccountKinds.IsDeposit(source.Kind))
            {
                errors.Add(S["Money leaves by bank file or check only from a checking or savings account."]);
            }

            currency ??= source.Currency;

            if (!string.Equals(currency, source.Currency, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(S["The disbursement must be in the currency of the account it leaves from, {0}.", source.Currency]);
            }
        }

        if (sendsToBankAccount)
        {
            var destination = string.IsNullOrEmpty(request.DestinationBankAccountId) ? null : await _bankAccounts.FindByIdAsync(request.DestinationBankAccountId, cancellationToken);

            if (destination is null)
            {
                errors.Add(S["Choose the payee's bank account."]);
            }
            else if (!BankAccountNumbers.HasNumbers(destination))
            {
                errors.Add(S["The payee's bank account has no routing or account number."]);
            }
            else if (!BankAccountKinds.IsDeposit(destination.Kind))
            {
                errors.Add(S["A bank file pays only into a checking or savings account."]);
            }
            else if (checksAccount ? destination.Status == BankAccountStatus.Closed : !destination.CanReceivePayments())
            {
                // A test entry or a small deposit is what checks an account, so it goes to one that is not verified yet.
                errors.Add(checksAccount
                    ? S["The payee's bank account is closed."]
                    : S["The payee's bank account is not verified: no money goes to it until it is."]);
            }
            else if (currency is not null && !string.Equals(currency, destination.Currency, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(S["The payee's bank account is in another currency, {0}.", destination.Currency]);
            }
        }

        if (string.IsNullOrEmpty(currency))
        {
            errors.Add(S["Enter the currency."]);
        }

        if (errors.Count > 0)
        {
            return new DisbursementResult { Errors = errors };
        }

        var disbursement = await _manager.NewAsync(cancellationToken: cancellationToken);

        disbursement.Payee = request.Payee;
        disbursement.PayeeName = request.PayeeName.Trim();
        disbursement.PayeeAddress = request.PayeeAddress;
        disbursement.IsBusinessPayee = request.IsBusinessPayee;
        disbursement.Amount = CurrencyScale.Round(request.Amount, currency);
        disbursement.Currency = currency.ToUpperInvariant();
        disbursement.Method = request.Method;
        disbursement.SourceBankAccountId = source?.ItemId;
        disbursement.DestinationBankAccountId = sendsToBankAccount ? request.DestinationBankAccountId : request.DestinationBankAccountId.NullIfEmpty();
        disbursement.SourceKind = request.SourceKind.NullIfEmpty();
        disbursement.SourceId = request.SourceId.NullIfEmpty();
        disbursement.AccessScope = disbursement.SourceKind is null ? null : request.AccessScope.NullIfEmpty();
        disbursement.Purpose = request.Purpose.NullIfEmpty();
        disbursement.Memo = string.IsNullOrWhiteSpace(request.Memo) ? null : request.Memo.Trim();
        disbursement.EffectiveDate = request.EffectiveDate;
        disbursement.IdempotencyKey = key;
        disbursement.IsPrenote = request.IsPrenote;
        disbursement.Status = DisbursementStatus.Pending;
        disbursement.CreatedUtc = _clock.UtcNow;

        await _manager.CreateAsync(disbursement, cancellationToken);
        await NotifyAsync(disbursement, DisbursementChangeKind.Created, null, cancellationToken);

        return new DisbursementResult { Disbursement = disbursement };
    }

    /// <inheritdoc />
    public Task<bool> CancelAsync(Disbursement disbursement, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(disbursement);

        // A batched one is cancelled by cancelling its open batch first.
        if (disbursement.Status != DisbursementStatus.Pending)
        {
            return Task.FromResult(false);
        }

        return MarkClosedAsync(disbursement, DisbursementStatus.Canceled, null, reason, cancellationToken);
    }

    /// <inheritdoc />
    public Task<(DisbursementBatch Batch, IReadOnlyList<string> Problems)> CreateBatchAsync(string providerName, IEnumerable<string> disbursementIds, DateOnly effectiveDate, CancellationToken cancellationToken = default)
        => CreateBatchAsync(providerName, disbursementIds, effectiveDate, null, cancellationToken);

    /// <inheritdoc />
    public async Task<(DisbursementBatch Batch, IReadOnlyList<string> Problems)> CreateBatchAsync(string providerName, IEnumerable<string> disbursementIds, DateOnly effectiveDate, string entryDescription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(disbursementIds);

        var problems = new List<string>();

        if (effectiveDate < await TodayAsync())
        {
            return (null, [S["The arrival date is in the past. Choose today or a later day."]]);
        }
        var provider = Providers.FirstOrDefault(entry => string.Equals(entry.Name, providerName, StringComparison.Ordinal));

        if (provider is null)
        {
            return (null, [S["Choose how the batch is sent."]]);
        }

        // In the order given, so the bank file lists the entries as the caller sent them.
        var order = disbursementIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
        var candidates = (await _manager.ListAsync(order, cancellationToken)).OrderBy(entry => order.IndexOf(entry.ItemId)).ToList();
        var chosen = new List<Disbursement>();

        foreach (var disbursement in candidates)
        {
            if (disbursement.IsHistorical || disbursement.Status != DisbursementStatus.Pending)
            {
                problems.Add(S["{0} to {1} is {2} and can't be batched.", Money(disbursement), disbursement.PayeeName, disbursement.Status.ToString()]);
            }
            else if (disbursement.Method != provider.Method)
            {
                problems.Add(S["{0} to {1} is not sent by {2}.", Money(disbursement), disbursement.PayeeName, provider.DisplayName]);
            }
            else if (chosen.Count > 0 && (!string.Equals(chosen[0].SourceBankAccountId, disbursement.SourceBankAccountId, StringComparison.Ordinal) || chosen[0].Currency != disbursement.Currency))
            {
                problems.Add(S["{0} to {1} leaves from another bank account or in another currency: batch it separately.", Money(disbursement), disbursement.PayeeName]);
            }
            else if (chosen.Count > 0 && !string.Equals(SourceAccessFilter.KeyOf(chosen[0].SourceKind, chosen[0].AccessScope), SourceAccessFilter.KeyOf(disbursement.SourceKind, disbursement.AccessScope), StringComparison.Ordinal))
            {
                // One source per batch, so who may see and release it is one rule the list can query.
                problems.Add(S["{0} to {1} pays a record of another kind or scope: batch it separately.", Money(disbursement), disbursement.PayeeName]);
            }
            else
            {
                chosen.Add(disbursement);
            }
        }

        if (chosen.Count == 0)
        {
            problems.Insert(0, S["No disbursement could be batched."]);

            return (null, problems);
        }

        var source = string.IsNullOrEmpty(chosen[0].SourceBankAccountId) ? null : await _bankAccounts.FindByIdAsync(chosen[0].SourceBankAccountId, cancellationToken);
        var batch = await _batches.NewAsync(cancellationToken: cancellationToken);

        batch.Provider = provider.Name;
        batch.SourceBankAccountId = chosen[0].SourceBankAccountId;
        batch.SourceBankAccountName = source?.Name;
        batch.EffectiveDate = effectiveDate;
        batch.DisbursementIds = chosen.Select(entry => entry.ItemId).ToList();
        batch.Sources = chosen
            .Where(entry => !string.IsNullOrEmpty(entry.SourceKind))
            .Select(entry => entry.SourceKind + "/" + entry.AccessScope)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        batch.SourceKind = chosen[0].SourceKind;
        batch.AccessScope = chosen[0].AccessScope;
        batch.EntryDescription = string.IsNullOrWhiteSpace(entryDescription) ? null : entryDescription.Trim().ToUpperInvariant();
        batch.Count = chosen.Count;
        batch.Currency = chosen[0].Currency;
        batch.TotalAmount = CurrencyScale.Round(chosen.Sum(entry => entry.Amount), batch.Currency);
        batch.Status = DisbursementBatchStatus.Open;
        batch.CreatedUtc = _clock.UtcNow;
        batch.CreatedBy = Actor().Name;

        var refusals = await provider.CheckBatchAsync(batch, cancellationToken);

        if (refusals.Count > 0)
        {
            return (null, refusals);
        }

        await _batches.CreateAsync(batch, cancellationToken);

        foreach (var disbursement in chosen)
        {
            await MoveAsync(disbursement, DisbursementStatus.Batched, DisbursementChangeKind.Batched, cancellationToken, moved =>
            {
                moved.BatchId = batch.ItemId;
                moved.Provider = provider.Name;
                moved.EffectiveDate = effectiveDate;
            });
        }

        await NotifyBatchAsync(batch, DisbursementBatchChangeKind.Created, null, null, 0, cancellationToken);

        return (batch, problems);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ReleaseBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        // One release at a time per batch: two clicks, or two people, send once.
        var (locker, locked) = await _locks.TryAcquireLockAsync(BatchLockKey(batch.ItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return [S["The batch is being released by someone else."]];
        }

        await using (locker)
        {
            // Read again inside the lock: the copy the caller holds may be from before another release.
            var current = await _batches.FindByIdAsync(batch.ItemId, cancellationToken) ?? batch;

            (var errors, current) = await ReleaseLockedAsync(current, cancellationToken);

            if (!ReferenceEquals(current, batch))
            {
                batch.Status = current.Status;
                batch.HasFile = current.HasFile;
                batch.FileName = current.FileName;
                batch.ReleasedUtc = current.ReleasedUtc;
                batch.ReleasedBy = current.ReleasedBy;
                batch.ProviderReference = current.ProviderReference;
            }

            return errors;
        }
    }

    // Returns the errors and the batch as saved: the commit below makes the session forget what it read, so the batch and
    // its disbursements are read again after it, and saving the copies read before would insert them a second time.
    private async Task<(IReadOnlyList<string> Errors, DisbursementBatch Batch)> ReleaseLockedAsync(DisbursementBatch batch, CancellationToken cancellationToken)
    {
        if (batch.Status == DisbursementBatchStatus.Releasing)
        {
            return ([S["The batch was being sent when something failed. Check with the provider what it received, then reopen the batch to send it again."]], batch);
        }

        if (batch.Status != DisbursementBatchStatus.Open)
        {
            return ([S["The batch was already released or cancelled."]], batch);
        }

        var provider = Providers.FirstOrDefault(entry => entry.Name == batch.Provider);

        if (provider is null)
        {
            return ([S["The feature that sends this batch is off."]], batch);
        }

        if ((await BatchedAsync(batch, cancellationToken)).Count == 0)
        {
            return ([S["The batch has no disbursement left to send."]], batch);
        }

        // Saved before the provider is called: a throw after it may have sent leaves the batch Releasing, never Open.
        batch.Status = DisbursementBatchStatus.Releasing;
        await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);
        await _committer.CommitAsync(cancellationToken);

        batch = await _batches.FindByIdAsync(batch.ItemId, cancellationToken) ?? batch;

        var disbursements = await BatchedAsync(batch, cancellationToken);
        var result = await provider.SubmitAsync(batch, disbursements, cancellationToken);

        if (!result.Succeeded)
        {
            // The provider says nothing was sent, so the batch can be released again.
            batch.Status = DisbursementBatchStatus.Open;
            await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);

            return (result.Errors.Count > 0 ? result.Errors : [S["The batch could not be sent."]], batch);
        }

        if (result.File is { Length: > 0 })
        {
            await _files.WriteAsync(batch.ItemId, result.File);
            batch.HasFile = true;
            batch.FileName = result.FileName;
        }

        foreach (var disbursement in disbursements)
        {
            var status = result.Statuses.GetValueOrDefault(disbursement.ItemId, DisbursementStatus.Submitted);
            var trace = result.TraceNumbers.GetValueOrDefault(disbursement.ItemId);
            var failure = result.FailureReasons.GetValueOrDefault(disbursement.ItemId);

            disbursement.TraceNumber = trace ?? disbursement.TraceNumber;
            disbursement.CheckId = result.CheckIds.GetValueOrDefault(disbursement.ItemId) ?? disbursement.CheckId;
            disbursement.SubmittedUtc = _clock.UtcNow;

            if (status is DisbursementStatus.Failed)
            {
                await MarkClosedAsync(disbursement, DisbursementStatus.Failed, null, failure, cancellationToken);

                continue;
            }

            if (status is DisbursementStatus.Settled)
            {
                await MoveAsync(disbursement, DisbursementStatus.Submitted, DisbursementChangeKind.Submitted, cancellationToken);
                await MoveAsync(disbursement, DisbursementStatus.Settled, DisbursementChangeKind.Settled, cancellationToken, moved => moved.ClosedUtc = _clock.UtcNow);

                continue;
            }

            await MoveAsync(disbursement, DisbursementStatus.Submitted, DisbursementChangeKind.Submitted, cancellationToken);
        }

        batch.ProviderReference = result.ProviderReference;
        batch.Status = disbursements.All(entry => entry.Status is DisbursementStatus.Settled or DisbursementStatus.Failed)
            ? DisbursementBatchStatus.Settled
            : DisbursementBatchStatus.Released;
        batch.ReleasedUtc = _clock.UtcNow;
        batch.ReleasedBy = Actor().Name;

        await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);
        await NotifyBatchAsync(batch, DisbursementBatchChangeKind.Released, DisbursementBatchStatus.Open, null, disbursements.Count(entry => entry.Status == DisbursementStatus.Settled), cancellationToken);
        await _committer.CommitAsync(cancellationToken);

        return ([], batch);
    }

    private async Task<List<Disbursement>> BatchedAsync(DisbursementBatch batch, CancellationToken cancellationToken)
        => [.. (await _manager.ListAsync(batch.DisbursementIds, cancellationToken))
            .Where(entry => entry.BatchId == batch.ItemId && entry.Status == DisbursementStatus.Batched)
            .OrderBy(entry => batch.DisbursementIds.IndexOf(entry.ItemId))];

    /// <inheritdoc />
    public async Task<bool> ReopenReleasingBatchAsync(DisbursementBatch batch, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var (locker, locked) = await _locks.TryAcquireLockAsync(BatchLockKey(batch.ItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return false;
        }

        await using (locker)
        {
            var current = await _batches.FindByIdAsync(batch.ItemId, cancellationToken) ?? batch;

            if (current.Status != DisbursementBatchStatus.Releasing)
            {
                return false;
            }

            current.Status = DisbursementBatchStatus.Open;
            current.ProviderReference = string.IsNullOrWhiteSpace(reason) ? current.ProviderReference : "Reopened: " + reason.Trim();
            await _batches.UpdateAsync(current, cancellationToken: cancellationToken);
            await NotifyBatchAsync(current, DisbursementBatchChangeKind.Reopened, DisbursementBatchStatus.Releasing, reason.NullIfEmpty(), 0, cancellationToken);
            await _committer.CommitAsync(cancellationToken);
            batch.Status = current.Status;

            return true;
        }
    }

    /// <inheritdoc />
    public Task<bool> RecordDownloadAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
        => ChangeFileAsync(batch, current => current.HasFile && current.Status != DisbursementBatchStatus.Canceled, current =>
        {
            current.DownloadedUtc = _clock.UtcNow;
            current.DownloadedBy = Actor().Name;
        }, cancellationToken);

    /// <inheritdoc />
    public Task<bool> MarkBatchSentAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
        => ChangeFileAsync(batch, current => current.Status == DisbursementBatchStatus.Released
            && current.DeliveredUtc is null
            && Providers.Any(provider => provider.Name == current.Provider && provider.IsSentByHand), current =>
        {
            current.DeliveredUtc = _clock.UtcNow;
            current.DeliveredBy = Actor().Name;
        }, cancellationToken);

    // Records what became of a batch's file under the batch's lock, and saves it before anything else happens.
    private async Task<bool> ChangeFileAsync(DisbursementBatch batch, Func<DisbursementBatch, bool> isAllowed, Action<DisbursementBatch> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var (locker, locked) = await _locks.TryAcquireLockAsync(BatchLockKey(batch.ItemId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return false;
        }

        await using (locker)
        {
            // Makes the session forget what it read before the lock, so the check below is of the batch as it is now.
            await _committer.CommitAsync(cancellationToken);

            if (await _batches.FindByIdAsync(batch.ItemId, cancellationToken) is not { } current || !isAllowed(current))
            {
                return false;
            }

            change(current);
            await _batches.UpdateAsync(current, cancellationToken: cancellationToken);
            await _committer.CommitAsync(cancellationToken);

            batch.DownloadedUtc = current.DownloadedUtc;
            batch.DownloadedBy = current.DownloadedBy;
            batch.DeliveredUtc = current.DeliveredUtc;
            batch.DeliveredBy = current.DeliveredBy;

            return true;
        }
    }

    /// <inheritdoc />
    public async Task<bool> CancelBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (batch.Status != DisbursementBatchStatus.Open)
        {
            return false;
        }

        foreach (var disbursement in await _manager.ListAsync(batch.DisbursementIds, cancellationToken))
        {
            if (disbursement.BatchId == batch.ItemId && disbursement.Status == DisbursementStatus.Batched)
            {
                await MoveAsync(disbursement, DisbursementStatus.Pending, DisbursementChangeKind.Unbatched, cancellationToken, moved =>
                {
                    moved.BatchId = null;
                    moved.Provider = null;
                });
            }
        }

        batch.Status = DisbursementBatchStatus.Canceled;
        await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);
        await NotifyBatchAsync(batch, DisbursementBatchChangeKind.Canceled, DisbursementBatchStatus.Open, null, 0, cancellationToken);

        return true;
    }

    /// <inheritdoc />
    public async Task<int> SettleBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (batch.Status != DisbursementBatchStatus.Released)
        {
            return 0;
        }

        // A bank file that was never sent moved no money, however long ago the batch was released.
        var check = await FindSettleProblemAsync(batch, cancellationToken);

        if (check.Problem is not null)
        {
            return 0;
        }

        await using var locker = await _locks.LockAllAsync([check.LockKey, BatchLockKey(batch.ItemId)], _lockTimeout, _lockExpiration);

        // Something is changing the batch or its file: the next time finds what became of it.
        if (locker is null)
        {
            return 0;
        }

        // Saves what the caller changed and makes the session forget what it read before the locks, so everything below is
        // as the database has it now.
        await _committer.CommitAsync(cancellationToken);

        if (await _batches.FindByIdAsync(batch.ItemId, cancellationToken) is not { } current)
        {
            return 0;
        }

        var count = current.Status == DisbursementBatchStatus.Released ? await SettleLockedAsync(current, check.LockKey, cancellationToken) : 0;

        batch.Status = current.Status;

        return count;
    }

    private async Task<int> SettleLockedAsync(DisbursementBatch batch, string lockKey, CancellationToken cancellationToken)
    {
        // The file was let go, rejected or recorded since the first look: another lock guards it, or a reason.
        if (await FindSettleProblemAsync(batch, cancellationToken) is not { Problem: null } check || !string.Equals(check.LockKey, lockKey, StringComparison.Ordinal))
        {
            return 0;
        }

        var submitted = await SubmittedAsync(batch, cancellationToken);
        var held = await ListHeldAsync(batch, submitted, cancellationToken);
        var count = 0;

        foreach (var disbursement in submitted)
        {
            if (!held.Contains(disbursement.ItemId) && await MarkSettledAsync(disbursement, cancellationToken))
            {
                count++;
            }
        }

        if (held.Count > 0)
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("{Count} disbursements of batch {BatchId} were not recorded as paid: the bank sent a return that names them, and nobody said yet whether they came back.", held.Count, batch.ItemId);
            }
        }
        else
        {
            batch.Status = DisbursementBatchStatus.Settled;
            await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);
            await NotifyBatchAsync(batch, DisbursementBatchChangeKind.Settled, DisbursementBatchStatus.Released, null, count, cancellationToken);
        }

        await _committer.CommitAsync(cancellationToken);

        return count;
    }

    private async Task<List<Disbursement>> SubmittedAsync(DisbursementBatch batch, CancellationToken cancellationToken)
        => [.. (await _manager.ListAsync(batch.DisbursementIds, cancellationToken))
            .Where(entry => entry.BatchId == batch.ItemId && entry.Status == DisbursementStatus.Submitted)];

    private async Task<IReadOnlyCollection<string>> ListHeldAsync(DisbursementBatch batch, List<Disbursement> submitted, CancellationToken cancellationToken)
        => submitted.Count > 0 && Providers.FirstOrDefault(entry => entry.Name == batch.Provider) is { } provider
            ? await provider.ListHeldAsync(batch, submitted, cancellationToken)
            : [];

    private static string BatchLockKey(string batchId)
        => "Disbursements:Batch:" + batchId;

    /// <inheritdoc />
    public async Task<string> CheckSettleAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if ((await FindSettleProblemAsync(batch, cancellationToken)).Problem is { } problem)
        {
            return problem;
        }

        var submitted = await SubmittedAsync(batch, cancellationToken);
        var held = await ListHeldAsync(batch, submitted, cancellationToken);

        if (held.Count == 0)
        {
            return null;
        }

        // What to search for: the return may have been imported by someone who could not see the payment.
        var traceNumbers = string.Join(", ", submitted.Where(disbursement => held.Contains(disbursement.ItemId)).Select(disbursement => disbursement.TraceNumber ?? disbursement.ItemId).Take(3));

        return S.Plural(
            held.Count,
            "The bank sent a return that names 1 disbursement of the batch, and nobody said yet whether it came back. Settle the return under ACH returns first. Its trace number is {1}.",
            "The bank sent returns that name {0} disbursements of the batch, and nobody said yet whether they came back. Settle the returns under ACH returns first. The first trace numbers are {1}.",
            traceNumbers).Value;
    }

    private async Task<DisbursementSettleCheck> FindSettleProblemAsync(DisbursementBatch batch, CancellationToken cancellationToken)
        => Providers.FirstOrDefault(entry => entry.Name == batch.Provider) is { } provider
            ? await provider.CheckSettleAsync(batch, cancellationToken)
            : new DisbursementSettleCheck(S["The feature that sends this batch is off, so nothing says whether it was sent. Turn it on first."]);

    /// <inheritdoc />
    public async Task<int> SettleReleasedBatchesAsync(int ageInDays, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ageInDays, 1);

        var before = _clock.UtcNow.AddDays(-ageInDays);
        var today = await TodayAsync();
        var count = 0;
        var skip = 0;

        while (true)
        {
            // Batches that don't settle now stay first in the list, in release order, so each round reads past them.
            var batches = await _batchStore.ListToSettleAsync(before, SettleBatchSize + skip, cancellationToken);
            var window = batches.Skip(skip).ToList();

            foreach (var batch in window)
            {
                var check = await FindSettleProblemAsync(batch, cancellationToken);

                if (check.Problem is not null)
                {
                    if (_logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("The disbursement batch {BatchId} was not recorded as paid: {Reason}", batch.ItemId, check.Problem);
                    }

                    skip++;

                    continue;
                }

                // Counted from the latest of the arrival day, the release day and the day the batch went to the bank: money
                // released early, or sent late, has not had its days to come back yet.
                var from = batch.EffectiveDate;

                foreach (var utc in new[] { batch.ReleasedUtc, check.SentUtc })
                {
                    if (utc is { } moment && await LocalDayAsync(moment) is var day && day > from)
                    {
                        from = day;
                    }
                }

                if (from.AddDays(ageInDays) > today)
                {
                    skip++;

                    continue;
                }

                count += await SettleBatchAsync(batch, cancellationToken);

                if (batch.Status == DisbursementBatchStatus.Released)
                {
                    skip++;
                }
            }

            if (window.Count < SettleBatchSize)
            {
                return count;
            }
        }
    }

    private async Task<DateOnly> LocalDayAsync(DateTime utc)
        => DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).DateTime);

    /// <inheritdoc />
    public Task<bool> MarkSettledAsync(Disbursement disbursement, CancellationToken cancellationToken = default)
        => MoveAsync(disbursement, DisbursementStatus.Settled, DisbursementChangeKind.Settled, cancellationToken, moved => moved.ClosedUtc = _clock.UtcNow);

    /// <inheritdoc />
    public Task<bool> MarkClosedAsync(Disbursement disbursement, DisbursementStatus status, string code, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(disbursement);

        var kind = status switch
        {
            DisbursementStatus.Returned => DisbursementChangeKind.Returned,
            DisbursementStatus.Failed => DisbursementChangeKind.Failed,
            DisbursementStatus.Canceled => DisbursementChangeKind.Canceled,
            DisbursementStatus.Reversed => DisbursementChangeKind.Reversed,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

        return MoveAsync(disbursement, status, kind, cancellationToken, moved =>
        {
            moved.FailureCode = code.NullIfEmpty();
            moved.FailureReason = reason.NullIfEmpty();
            moved.ClosedUtc = _clock.UtcNow;
        });
    }

    /// <inheritdoc />
    public async Task<bool> RejectBatchAsync(DisbursementBatch batch, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (batch.Status is not (DisbursementBatchStatus.Released or DisbursementBatchStatus.Settled))
        {
            return false;
        }

        foreach (var disbursement in await _manager.ListAsync(batch.DisbursementIds, cancellationToken))
        {
            if (disbursement.BatchId != batch.ItemId)
            {
                continue;
            }

            // One taken as paid can't fail any more: its money came back, which is what returned says.
            if (disbursement.Status is DisbursementStatus.Submitted or DisbursementStatus.Settled)
            {
                await MarkClosedAsync(disbursement, disbursement.Status == DisbursementStatus.Submitted ? DisbursementStatus.Failed : DisbursementStatus.Returned, null, reason, cancellationToken);
            }
        }

        var previous = batch.Status;

        batch.Status = DisbursementBatchStatus.Canceled;
        await _batches.UpdateAsync(batch, cancellationToken: cancellationToken);
        await NotifyBatchAsync(batch, DisbursementBatchChangeKind.Canceled, previous, reason.NullIfEmpty(), 0, cancellationToken);

        return true;
    }

    private async Task<bool> MoveAsync(Disbursement disbursement, DisbursementStatus status, DisbursementChangeKind kind, CancellationToken cancellationToken, Action<Disbursement> apply = null)
    {
        ArgumentNullException.ThrowIfNull(disbursement);

        if (disbursement.IsHistorical || !DisbursementStatuses.Transitions.CanMove(disbursement.Status, status))
        {
            return false;
        }

        var previous = disbursement.Status;

        apply?.Invoke(disbursement);
        disbursement.Status = status;

        await _manager.UpdateAsync(disbursement, cancellationToken: cancellationToken);
        await NotifyAsync(disbursement, kind, previous, cancellationToken);

        return true;
    }

    private async Task NotifyAsync(Disbursement disbursement, DisbursementChangeKind kind, DisbursementStatus? previous, CancellationToken cancellationToken)
    {
        var (name, id) = Actor();
        var change = new DisbursementChange
        {
            Disbursement = disbursement,
            Kind = kind,
            PreviousStatus = previous,
            Actor = name,
            ActorId = id,
        };

        foreach (var observer in _observers)
        {
            await observer.OnChangedAsync(change, cancellationToken);
        }
    }

    private async Task NotifyBatchAsync(DisbursementBatch batch, DisbursementBatchChangeKind kind, DisbursementBatchStatus? previous, string reason, int settled, CancellationToken cancellationToken)
    {
        var (name, id) = Actor();
        var change = new DisbursementBatchChange
        {
            Batch = batch,
            Kind = kind,
            PreviousStatus = previous,
            Reason = reason,
            Settled = settled,
            Actor = name,
            ActorId = id,
        };

        foreach (var observer in _batchObservers)
        {
            await observer.OnChangedAsync(change, cancellationToken);
        }
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private static string Money(Disbursement disbursement)
        => AccountCheckAmounts.AreHidden(disbursement.SourceKind) ? AccountCheckAmounts.Mask : CurrencyScale.Format(disbursement.Amount, disbursement.Currency);

    private (string Name, string Id) Actor()
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return user?.Identity?.IsAuthenticated == true
            ? (user.Identity.Name, user.FindFirstValue(ClaimTypes.NameIdentifier))
            : (null, null);
    }
}

internal static class DisbursementStringExtensions
{
    public static string NullIfEmpty(this string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
