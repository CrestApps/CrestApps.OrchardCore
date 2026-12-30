using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Makes bank debits, puts them in bank files, clears them and stops them.
/// </summary>
/// <remarks>
/// A debit in no bank file changes only under <see cref="BankDebitLockKeys.Waiting"/>, and one in a file only under the
/// lock of that file, which ACH Origination holds too while it sends, rejects or returns it. Each is read again under the
/// lock, and saving a copy that changed meanwhile fails.
/// </remarks>
public sealed class BankDebitService : IBankDebitService
{
    /// <summary>
    /// The most debits one bank file is made of.
    /// </summary>
    internal const int MaxDebitsPerFile = 1_000;

    private const int MaxPerRun = 5_000;

    // Files are made a few days ahead at most.
    private const int MaxDaysAhead = 30;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IBankDebitStore _store;
    private readonly BankDebitRules _rules;
    private readonly BankDebitChanges _changes;
    private readonly BankDebitTransmissions _transmissions;
    private readonly IEnumerable<IBankDebitProvider> _providers;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IPaymentAuthorizationService _authorizations;
    private readonly INamedCatalog<AchOriginatorProfile> _originators;
    private readonly IAchFileService _files;
    private readonly IBankingCalendar _calendar;
    private readonly ISiteService _siteService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitService"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="rules">Says whether money may be taken.</param>
    /// <param name="changes">Saves debits with their observers.</param>
    /// <param name="transmissions">Moves debits along once their file was sent.</param>
    /// <param name="providers">The ways debits reach the banks.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="authorizations">The payment authorizations.</param>
    /// <param name="originators">The ACH originators.</param>
    /// <param name="files">The bank files.</param>
    /// <param name="calendar">The banking days.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="httpContextAccessor">The signed-in person.</param>
    /// <param name="locks">The locks.</param>
    /// <param name="session">The unit of work.</param>
    /// <param name="localClock">The site's local time.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitService(
        IBankDebitStore store,
        BankDebitRules rules,
        BankDebitChanges changes,
        BankDebitTransmissions transmissions,
        IEnumerable<IBankDebitProvider> providers,
        IBankAccountManager bankAccounts,
        IPaymentAuthorizationService authorizations,
        INamedCatalog<AchOriginatorProfile> originators,
        IAchFileService files,
        IBankingCalendar calendar,
        ISiteService siteService,
        IHttpContextAccessor httpContextAccessor,
        IDistributedLock locks,
        ISession session,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<BankDebitService> stringLocalizer)
    {
        _store = store;
        _rules = rules;
        _changes = changes;
        _transmissions = transmissions;
        _providers = providers;
        _bankAccounts = bankAccounts;
        _authorizations = authorizations;
        _originators = originators;
        _files = files;
        _calendar = calendar;
        _siteService = siteService;
        _httpContextAccessor = httpContextAccessor;
        _locks = locks;
        _session = session;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<BankDebit> FindAsync(string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id) ? null : await _store.FindByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    public async Task<BankDebit> FindByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(idempotencyKey) ? null : await _store.FindByKeyAsync(idempotencyKey.Trim(), cancellationToken);

    /// <inheritdoc />
    public async Task<BankDebitResult> CheckAsync(BankDebitRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (debit, refusal) = await DescribeAsync(request, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        if (await _store.FindOpenAsync(debit.Source, cancellationToken) is { } open && open.IdempotencyKey != debit.IdempotencyKey)
        {
            return AlreadyPaying();
        }

        var account = await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken);
        var authorization = await _rules.FindAuthorizationAsync(debit, PayersOf(request, account), cancellationToken);
        var today = await TodayAsync();

        return Refused(await _rules.CheckAuthorizationAsync(account, authorization, today, today, cancellationToken: cancellationToken));
    }

    /// <inheritdoc />
    public async Task<BankDebitResult> CreateAsync(BankDebitRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Trimmed(request.IdempotencyKey) is not { Length: <= BankDebitsConstants.MaxKeyLength } key || request.Source.IsEmpty)
        {
            throw new ArgumentException($"A debit needs a key of at most {BankDebitsConstants.MaxKeyLength} characters and the record it pays.", nameof(request));
        }

        // One request at a time for the key and for the record, from the read to the commit: a double click, two workers and
        // a second way to pay the same invoice all wait here.
        await using var locker = await _locks.LockAllAsync([BankDebitLockKeys.Key(key), BankDebitLockKeys.Source(request.Source.Kind, request.Source.Id)], _lockTimeout, _lockExpiration);

        if (locker is null)
        {
            return Busy();
        }

        if (await _store.FindByKeyAsync(key, cancellationToken) is { } existing)
        {
            return Repeat(existing, request);
        }

        var (debit, refusal) = await DescribeAsync(request, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        if (await _store.FindOpenAsync(request.Source, cancellationToken) is not null)
        {
            return AlreadyPaying();
        }

        var account = await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken);
        PaymentAuthorization authorization = null;

        foreach (var payer in PayersOf(request, account))
        {
            var reservation = await _authorizations.ReserveAsync(BankDebitRules.Query(debit, payer), BankDebitChargeKeys.Of(key), cancellationToken);

            if (reservation.IsBusy)
            {
                return Busy();
            }

            if (reservation.Succeeded)
            {
                authorization = reservation.Authorization;

                break;
            }
        }

        // Counting the debit saved the unit of work, so everything is read again.
        var today = await TodayAsync();

        account = await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken);

        var verdict = _rules.CheckAccount(account);

        if (verdict.IsAllowed)
        {
            verdict = await _rules.CheckAuthorizationAsync(account, authorization, today, today, cancellationToken: cancellationToken);
        }

        if (!verdict.IsAllowed)
        {
            if (authorization is not null)
            {
                await _authorizations.ReleaseAsync(authorization.ItemId, BankDebitChargeKeys.Of(key), cancellationToken);
            }

            return Refused(verdict);
        }

        debit.AuthorizationId = authorization.ItemId;
        debit.AuthorizationPayer = authorization.Payer;
        debit.IsSingle = authorization.Scope.Frequency == PaymentAuthorizationFrequency.Once;
        debit.SecCode = SecCodeOf(authorization);

        await _changes.SaveAsync(debit, BankDebitChangeKind.Created, isNew: true, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return new BankDebitResult { Debit = debit };
    }

    /// <inheritdoc />
    public async Task<bool> CancelAsync(string id, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        await using var locker = await LockAsync(BankDebitLockKeys.Waiting);

        if (locker is null || await _store.ReloadAsync(id, cancellationToken) is not { } debit)
        {
            return false;
        }

        if (debit.Status == BankDebitStatus.Canceled)
        {
            return true;
        }

        if (debit.Status != BankDebitStatus.Created)
        {
            return false;
        }

        await EndAsync(debit, new BankDebitVerdict(string.IsNullOrWhiteSpace(reason) ? S["Canceled."] : reason.Trim(), BankDebitFailure.None), cancellationToken);

        return true;
    }

    /// <inheritdoc />
    public async Task<BankDebitFileResult> CreateFileAsync(BankDebitFileRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new BankDebitFileResult();
        var originator = string.IsNullOrEmpty(request.OriginatorId) ? null : await _originators.FindByIdAsync(request.OriginatorId, cancellationToken);

        if (originator is not { IsEnabled: true })
        {
            result.Problems.Add(S["Choose an ACH originator that is on."]);

            return result;
        }

        var today = await TodayAsync();
        var effectiveDate = request.EffectiveDate ?? _calendar.NextBusinessDay(today);

        // A mistyped year would hold the debits in a file for a day nobody meant.
        if (effectiveDate > today.AddDays(MaxDaysAhead))
        {
            result.Problems.Add(S["Choose a day within the next {0} days.", MaxDaysAhead]);

            return result;
        }

        if (await _files.CheckArrivalDateAsync(originator, effectiveDate, cancellationToken) is { } refusal)
        {
            result.Problems.Add(refusal);

            return result;
        }

        var chosen = request.DebitIds?.Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal) ?? [];
        var waiting = (await _store.ListDueAsync(BankDebitStatus.Created, effectiveDate, MaxPerRun, cancellationToken))
            .Where(debit => chosen.Count == 0 || chosen.Contains(debit.ItemId))
            .Select(debit => debit.ItemId)
            .ToList();
        var ready = new List<string>();

        foreach (var id in waiting)
        {
            switch (await ConfirmAsync(id, effectiveDate, today, result, cancellationToken))
            {
                case true:
                    ready.Add(id);

                    break;
                case false:
                    result.Ended++;

                    break;
                default:
                    result.Waiting++;

                    break;
            }
        }

        if (ready.Count > 0)
        {
            await SubmitAsync(ready, originator, effectiveDate, today, result, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<BankDebitAdvanceResult> AdvanceAsync(CancellationToken cancellationToken = default)
    {
        var today = await TodayAsync();
        var stopped = 0;

        var batched = (await _store.ListDueAsync(BankDebitStatus.Batched, null, MaxPerRun, cancellationToken))
            .Select(debit => (debit.ItemId, debit.Current?.FileId))
            .ToList();

        // A file that was sent while this feature was off told nobody.
        foreach (var fileId in batched.Select(debit => debit.FileId).Where(fileId => !string.IsNullOrEmpty(fileId)).Distinct(StringComparer.Ordinal))
        {
            await CatchUpAsync(fileId, cancellationToken);
        }

        foreach (var (id, _) in batched)
        {
            stopped += await StopAsync(id, today, cancellationToken) ? 1 : 0;
        }

        var due = (await _store.ListDueAsync(BankDebitStatus.Transmitted, today, MaxPerRun, cancellationToken))
            .Concat(await _store.ListDueAsync(BankDebitStatus.Settling, today, MaxPerRun, cancellationToken))
            .Where(debit => !string.IsNullOrEmpty(debit.Current?.FileId))
            .GroupBy(debit => debit.Current.FileId, debit => debit.ItemId, StringComparer.Ordinal)
            .Select(group => (FileId: group.Key, Ids: group.ToList()))
            .ToList();
        var settling = 0;
        var cleared = 0;

        foreach (var (fileId, ids) in due)
        {
            await using var locker = await LockAsync(AchFileLockKeys.File(fileId));

            if (locker is null)
            {
                continue;
            }

            var debits = new List<BankDebit>();

            foreach (var id in ids)
            {
                if (await _store.ReloadAsync(id, cancellationToken) is { Status: BankDebitStatus.Transmitted or BankDebitStatus.Settling } debit && debit.Current?.FileId == fileId)
                {
                    debits.Add(debit);
                }
            }

            var held = await ListHeldAsync(debits, cancellationToken);

            foreach (var debit in debits)
            {
                var clears = debit.Current.ClearsOn <= today && !held.Contains(debit.ItemId);

                if (!clears && (debit.Status == BankDebitStatus.Settling || debit.Current.EffectiveDate > today))
                {
                    continue;
                }

                if (!clears)
                {
                    debit.Status = BankDebitStatus.Settling;
                    await _store.UpdateAsync(debit, cancellationToken);
                    settling++;

                    continue;
                }

                debit.Status = BankDebitStatus.Cleared;
                debit.ClearedUtc = _clock.UtcNow;
                await _changes.SaveAsync(debit, BankDebitChangeKind.Cleared, cancellationToken: cancellationToken);
                cleared++;
            }

            await _session.SaveChangesAsync(cancellationToken);
        }

        return new BankDebitAdvanceResult(settling, cleared, stopped);
    }

    /// <inheritdoc />
    public async Task<int> StopAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default)
    {
        var today = await TodayAsync();
        var stopped = 0;

        foreach (var id in await _store.ListOpenIdsAsync(bankAccountId, authorizationId, cancellationToken))
        {
            stopped += await StopAsync(id, today, cancellationToken) ? 1 : 0;
        }

        return stopped;
    }

    /// <inheritdoc />
    public async Task<bool> ReviewAsync(string id, string note, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id) || await _store.FindByIdAsync(id, cancellationToken) is not { } known)
        {
            return false;
        }

        await using var locker = await LockAsync(LockKeyOf(known));

        if (locker is null || await _store.ReloadAsync(id, cancellationToken) is not { NeedsReview: true } debit)
        {
            return false;
        }

        debit.NeedsReview = false;
        debit.ReviewNote = Trimmed(note) ?? debit.ReviewNote;
        debit.ReviewedBy = AchOriginationActor.Of(_httpContextAccessor).Name;
        debit.ReviewedUtc = _clock.UtcNow;
        await _changes.SaveAsync(debit, BankDebitChangeKind.Reviewed, cancellationToken: cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return true;
    }

    /// <inheritdoc />
    public async Task<bool> IsHeldAsync(BankDebit debit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debit);

        return (await ListHeldAsync([debit], cancellationToken)).Contains(debit.ItemId);
    }

    private async Task CatchUpAsync(string fileId, CancellationToken cancellationToken)
    {
        if (await _files.FindByIdAsync(fileId, cancellationToken) is not { TransmittedUtc: not null })
        {
            return;
        }

        await using var locker = await LockAsync(AchFileLockKeys.File(fileId));

        if (locker is not null
            && await _files.FindByIdAsync(fileId, cancellationToken) is { TransmittedUtc: not null, Status: not AchFileStatus.Rejected } file
            && await _transmissions.ApplyAsync(file, cancellationToken) > 0)
        {
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    // Everything the request says, checked without looking at an authorization. The account must belong to someone the
    // payer may pay for, whoever sends the request.
    private async Task<(BankDebit Debit, BankDebitResult Refusal)> DescribeAsync(BankDebitRequest request, CancellationToken cancellationToken)
    {
        var settings = (await _siteService.GetSettingsAsync<BankDebitSettings>()).Normalized();

        if (!string.Equals(request.Currency, BankDebitsConstants.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return (null, Refused(S["Only US dollars can be collected from a bank account."], BankDebitFailure.Other));
        }

        if (request.Amount <= 0 || request.Amount > BankDebitsConstants.MaxEntryAmount || request.Amount != CurrencyScale.Round(request.Amount, BankDebitsConstants.Currency))
        {
            return (null, Refused(S["The amount can't be collected from a bank account."], BankDebitFailure.Other));
        }

        if (settings.MaxAmount is { } most && request.Amount > most)
        {
            return (null, Refused(S["At most {0} can be collected from a bank account at a time.", CurrencyScale.FormatForDisplay(most, BankDebitsConstants.Currency, CultureInfo.CurrentCulture) + " " + BankDebitsConstants.Currency], BankDebitFailure.Other));
        }

        var account = string.IsNullOrEmpty(request.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(request.BankAccountId, cancellationToken);

        if (request.Payer.IsEmpty || account is null || account.Owner.IsEmpty || !OwnersOf(request).Contains(account.Owner))
        {
            return (null, Refused(S["Choose one of the payer's bank accounts."], BankDebitFailure.AccountUnusable));
        }

        var verdict = _rules.CheckAccount(account);

        if (!verdict.IsAllowed)
        {
            return (null, Refused(verdict));
        }

        var id = UniqueId.GenerateId();

        return (new BankDebit
        {
            ItemId = id,
            Payer = request.Payer,
            PayerName = Trimmed(request.PayerName) ?? account.HolderName,
            Amount = request.Amount,
            Currency = BankDebitsConstants.Currency,
            BankAccountId = account.ItemId,
            AccountLastFour = BankAccountNumbers.LastDigits(account),
            AccountHolder = account.HolderName,
            MethodReference = request.MethodReference,
            Source = request.Source,
            CoveredBy = request.CoveredBy is { Count: > 0 } ? [.. request.CoveredBy] : [request.Source],
            Description = Trimmed(request.Description),
            StatementReference = Trimmed(request.StatementReference),
            IdempotencyKey = Trimmed(request.IdempotencyKey),
            Provider = BankDebitsConstants.Providers.Nacha,
            Status = BankDebitStatus.Created,
            Presentments = [new BankDebitPresentment { OwnerId = id }],
            CreatedUtc = _clock.UtcNow,
            CreatedBy = Trimmed(request.CreatedBy),
        }, null);
    }

    // Asks whether a waiting debit may go in a file, and counts it on its authorization for this period. True when it may,
    // false when it ended, and null when it waits for another time.
    private async Task<bool?> ConfirmAsync(string id, DateOnly effectiveDate, DateOnly today, BankDebitFileResult result, CancellationToken cancellationToken)
    {
        if (await _store.ReloadAsync(id, cancellationToken) is not { Status: BankDebitStatus.Created } debit)
        {
            return null;
        }

        var verdict = await _rules.CheckAsync(debit, effectiveDate, today, cancellationToken);

        // One the bank returned is the same charge when it is presented again, and counted already.
        if (verdict.IsAllowed && debit.Presentments.Count == 1)
        {
            var reservation = await _authorizations.ReserveAsync(BankDebitRules.Query(debit, debit.AuthorizationPayer), BankDebitChargeKeys.Of(debit.IdempotencyKey), cancellationToken);

            if (reservation.IsBusy)
            {
                return null;
            }

            if (reservation.IsLimitReached)
            {
                verdict = BankDebitRules.Waits(S["The authorization's limit for this period is used up. It goes on in the next period."]);
            }
            else if (!reservation.Succeeded)
            {
                verdict = _rules.Unauthorized();
            }
            else if (reservation.Authorization.ItemId != debit.AuthorizationId)
            {
                // The debit is recorded under the other one, so it doesn't count on this one either.
                await _authorizations.ReleaseAsync(reservation.Authorization.ItemId, BankDebitChargeKeys.Of(debit.IdempotencyKey), cancellationToken);
                verdict = _rules.Unauthorized();
            }
        }

        if (verdict.IsAllowed)
        {
            return true;
        }

        if (verdict.Kind != BankDebitVerdictKind.Ends)
        {
            result.Problems.Add(S["{0} from {1} waits: {2}", Money(debit.Amount), debit.PayerName, verdict.Reason]);
            await KeepWaitingReasonAsync(id, verdict.Reason, cancellationToken);

            return null;
        }

        await using var locker = await LockAsync(BankDebitLockKeys.Waiting);

        if (locker is null || await _store.ReloadAsync(id, cancellationToken) is not { Status: BankDebitStatus.Created } current)
        {
            return null;
        }

        await EndAsync(current, verdict, cancellationToken);
        result.Problems.Add(S["{0} from {1} is not collected: {2}", Money(current.Amount), current.PayerName, verdict.Reason]);

        return false;
    }

    private async Task SubmitAsync(List<string> ids, AchOriginatorProfile originator, DateOnly effectiveDate, DateOnly today, BankDebitFileResult result, CancellationToken cancellationToken)
    {
        await using var locker = await LockAsync(BankDebitLockKeys.Waiting);

        if (locker is null)
        {
            result.Waiting += ids.Count;
            result.Problems.Add(S["Another file of debits is being made. Try again in a moment."]);

            return;
        }

        var saysWhy = false;

        async Task LeaveOutAsync(BankDebit debit, string reason)
        {
            result.Waiting++;

            if (!string.Equals(debit.WaitingReason, reason, StringComparison.Ordinal))
            {
                debit.WaitingReason = reason;
                saysWhy = true;
                await _store.UpdateAsync(debit, cancellationToken);
            }
        }

        // A file above the originator's limits is refused as a whole, so it takes the oldest debits that fit and the others
        // wait for the next one.
        var most = new[] { originator.MaxFileDebits, originator.MaxDayDebits }.Where(limit => limit is not null).Min();
        var chosen = new List<BankDebit>();
        var total = 0m;

        foreach (var id in ids)
        {
            if (await _store.ReloadAsync(id, cancellationToken) is not { Status: BankDebitStatus.Created } debit)
            {
                result.Waiting++;

                continue;
            }

            if (await _rules.CheckAsync(debit, effectiveDate, today, cancellationToken) is { IsAllowed: false } verdict)
            {
                await LeaveOutAsync(debit, verdict.Reason);

                continue;
            }

            if (debit.Presentments.Count > 1 && debit.OriginatorId != originator.ItemId)
            {
                await LeaveOutAsync(debit, S["Only the ACH originator that presented it before may present it again."]);
                result.Problems.Add(S["{0} from {1} is presented again only by the ACH originator that presented it before.", Money(debit.Amount), debit.PayerName]);

                continue;
            }

            if (debit.Amount > most)
            {
                await LeaveOutAsync(debit, S["It is above what {0} may collect in one file.", originator.Name]);
                result.Problems.Add(S["{0} from {1} is above what {2} may collect in one file.", Money(debit.Amount), debit.PayerName, originator.Name]);

                continue;
            }

            if (chosen.Count >= MaxDebitsPerFile || total + debit.Amount > most)
            {
                await LeaveOutAsync(debit, S["The last file was full. It goes in a next one."]);

                continue;
            }

            chosen.Add(debit);
            total += debit.Amount;
        }

        if (chosen.Count == 0)
        {
            if (saysWhy)
            {
                await _session.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var provider = _providers.FirstOrDefault(entry => entry.Name == BankDebitsConstants.Providers.Nacha)
            ?? throw new InvalidOperationException("No provider of bank debits makes bank files.");

        // Read before the numbers are, so a correction that comes in between counts as newer than the file.
        var batchedUtc = _clock.UtcNow;
        var submitted = await provider.SubmitAsync(new BankDebitSubmission
        {
            Id = UniqueId.GenerateId(),
            Originator = originator,
            EffectiveDate = effectiveDate,
            Debits = chosen,
        }, cancellationToken);

        if (!submitted.Succeeded)
        {
            foreach (var error in submitted.Errors)
            {
                result.Problems.Add(error);
            }

            // Lets go of the bank's number sequence, which stays locked until the unit of work is saved.
            await _session.SaveChangesAsync(cancellationToken);

            // What is wrong can name another payer, so only a debit that was alone in the file says it.
            var why = chosen.Count == 1
                ? S["The bank file could not be made: {0}", string.Join(' ', submitted.Errors)]
                : S["The bank file could not be made, because of its ACH originator or of one of its debits. Make the file by hand to see why."];

            foreach (var id in chosen.Select(debit => debit.ItemId).ToArray())
            {
                if (await _store.ReloadAsync(id, cancellationToken) is { Status: BankDebitStatus.Created } debit)
                {
                    await LeaveOutAsync(debit, why);
                }
                else
                {
                    result.Waiting++;
                }
            }

            if (saysWhy)
            {
                await _session.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        foreach (var debit in chosen)
        {
            var presentment = debit.Current;

            presentment.FileId = submitted.FileId;
            presentment.TraceNumber = submitted.TraceNumbers[presentment.OwnerId];
            presentment.EffectiveDate = effectiveDate;
            presentment.BatchedUtc = batchedUtc;
            debit.OriginatorId = originator.ItemId;
            debit.AccountLastFour = await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken) is { } account ? BankAccountNumbers.LastDigits(account) : debit.AccountLastFour;
            debit.Status = BankDebitStatus.Batched;
            debit.WaitingReason = null;
            await _changes.SaveAsync(debit, BankDebitChangeKind.Batched, cancellationToken: cancellationToken);
        }

        // The file and its debits are saved together, or neither is.
        await _session.SaveChangesAsync(cancellationToken);

        result.FileId = submitted.FileId;
        result.FileName = submitted.FileName;
        result.Count = chosen.Count;
        result.Total = total;
    }

    private async Task<bool> StopAsync(string id, DateOnly today, CancellationToken cancellationToken)
    {
        if (await _store.ReloadAsync(id, cancellationToken) is not { IsOpen: true } debit)
        {
            return false;
        }

        // One in a file goes on under an authorization that ran out meanwhile, because it covered the day of the file.
        var verdict = await _rules.CheckAsync(debit, debit.Status == BankDebitStatus.Created ? today : null, today, cancellationToken);

        if (verdict.Kind == BankDebitVerdictKind.Waits && debit.Status == BankDebitStatus.Created)
        {
            await KeepWaitingReasonAsync(id, verdict.Reason, cancellationToken);
        }

        if (verdict.IsAllowed || verdict.Kind == BankDebitVerdictKind.Waits)
        {
            return false;
        }

        // A file that never left the site is given up, so its other debits wait for a new one without this debit.
        if (debit.Status == BankDebitStatus.Batched
            && await _files.FindByIdAsync(debit.Current.FileId, cancellationToken) is { Status: AchFileStatus.Created } file
            && !await _files.MayBeAtBankAsync(file, cancellationToken))
        {
            await _files.RejectAsync(file.ItemId, S["A debit in the file may no longer be made: {0}", verdict.Reason], cancellationToken: cancellationToken);

            if (await _store.ReloadAsync(id, cancellationToken) is not { IsOpen: true } released)
            {
                return false;
            }

            debit = released;

            // Out of the file, it is asked again as one that waits: a new file may do.
            if (debit.Status == BankDebitStatus.Created)
            {
                verdict = await _rules.CheckAsync(debit, today, today, cancellationToken);

                if (verdict.Kind == BankDebitVerdictKind.Waits)
                {
                    await KeepWaitingReasonAsync(id, verdict.Reason, cancellationToken);
                }
            }
        }

        if (verdict.IsAllowed || verdict.Kind != BankDebitVerdictKind.Ends)
        {
            return false;
        }

        if (debit.Status == BankDebitStatus.Created)
        {
            await using var waiting = await LockAsync(BankDebitLockKeys.Waiting);

            if (waiting is null || await _store.ReloadAsync(id, cancellationToken) is not { Status: BankDebitStatus.Created } current)
            {
                return false;
            }

            await EndAsync(current, verdict, cancellationToken);

            return true;
        }

        await using var locker = await LockAsync(LockKeyOf(debit));

        // Asked once: a person who dealt with it is not asked again.
        if (locker is null || await _store.ReloadAsync(id, cancellationToken) is not { IsOpen: true, NeedsReview: false, ReviewedUtc: null } sent)
        {
            return false;
        }

        sent.NeedsReview = true;
        sent.ReviewNote = S["The bank may have the debit already. {0} Ask the bank to stop it, or give the money back once it arrived.", verdict.Reason];
        await _store.UpdateAsync(sent, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return true;
    }

    // Staff read on the debit why it is still not in a bank file. Nothing is lost when somebody else changes it right now:
    // it is asked again for the next file.
    private async Task KeepWaitingReasonAsync(string id, string reason, CancellationToken cancellationToken)
    {
        await using var locker = await LockAsync(BankDebitLockKeys.Waiting);

        if (locker is null
            || await _store.ReloadAsync(id, cancellationToken) is not { Status: BankDebitStatus.Created } debit
            || string.Equals(debit.WaitingReason, reason, StringComparison.Ordinal))
        {
            return;
        }

        debit.WaitingReason = reason;
        await _store.UpdateAsync(debit, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    // Ends a debit that is in no file, under the lock of the waiting ones, and saves it. One the bank returned before ends
    // with that return.
    private async Task EndAsync(BankDebit debit, BankDebitVerdict verdict, CancellationToken cancellationToken)
    {
        var wasPresented = WasPresented(debit);

        debit.Status = wasPresented ? BankDebitStatus.Returned : BankDebitStatus.Canceled;
        debit.EndedUtc = _clock.UtcNow;
        debit.Failure = wasPresented && verdict.Failure == BankDebitFailure.None ? BankDebitFailure.InsufficientFunds : verdict.Failure;
        debit.FailureReason = verdict.Reason;
        debit.WaitingReason = null;

        // Staff correct what is wrong, or decide about what is still owed.
        if (verdict.Failure is BankDebitFailure.AuthorizationMismatch or BankDebitFailure.NoLongerOwed)
        {
            debit.NeedsReview = true;
            debit.ReviewNote = verdict.Reason;
        }

        await _changes.SaveAsync(debit, wasPresented ? BankDebitChangeKind.Returned : BankDebitChangeKind.Canceled, cancellationToken: cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    private async Task<HashSet<string>> ListHeldAsync(List<BankDebit> debits, CancellationToken cancellationToken)
    {
        var held = new HashSet<string>(StringComparer.Ordinal);

        foreach (var group in debits.GroupBy(debit => debit.Provider, StringComparer.Ordinal))
        {
            // Without the provider nobody can say whether the bank sent something back, so nothing clears.
            held.UnionWith(_providers.FirstOrDefault(provider => provider.Name == group.Key) is { } provider
                ? await provider.ListHeldAsync([.. group], cancellationToken)
                : group.Select(debit => debit.ItemId));
        }

        return held;
    }

    private static bool WasPresented(BankDebit debit)
        => debit.Presentments.Any(presentment => !string.IsNullOrEmpty(presentment.ReturnCode));

    private static string LockKeyOf(BankDebit debit)
        => string.IsNullOrEmpty(debit.Current?.FileId) ? BankDebitLockKeys.Waiting : AchFileLockKeys.File(debit.Current.FileId);

    private static IReadOnlyList<PartyRef> OwnersOf(BankDebitRequest request)
        => request.AccountOwners is { Count: > 0 } ? [request.Payer, .. request.AccountOwners] : [request.Payer];

    // The payer's own authorization first, then one the account's owner gave for them.
    private static IEnumerable<PartyRef> PayersOf(BankDebitRequest request, BankAccount account)
        => new[] { request.Payer, account.Owner }.Distinct();

    private static string SecCodeOf(PaymentAuthorization authorization)
    {
        var details = authorization.TryGet<BankDebitAuthorizationDetails>(out var stored) ? stored : new BankDebitAuthorizationDetails();

        return details.StandardEntryClass is { } code && AchSecCodes.IsSupported(code)
            ? code
            : details.HolderType == BankAccountHolderType.Business ? AchSecCodes.Ccd : AchSecCodes.Web;
    }

    private BankDebitResult Repeat(BankDebit existing, BankDebitRequest request)
        => existing.Payer == request.Payer
            && existing.Source == request.Source
            && existing.Amount == request.Amount
            && string.Equals(existing.BankAccountId, request.BankAccountId, StringComparison.Ordinal)
            && string.Equals(existing.Currency, request.Currency, StringComparison.OrdinalIgnoreCase)
                ? new BankDebitResult { Debit = existing, AlreadyExisted = true }
                : new BankDebitResult { Debit = existing, AlreadyExisted = true, Failure = BankDebitFailure.Other, Errors = [S["The key was already used for another debit."]] };

    private BankDebitResult AlreadyPaying()
        => Refused(S["A bank payment for this is on its way already."], BankDebitFailure.Other);

    private BankDebitResult Busy()
        => new() { IsBusy = true, Errors = [S["Another request is changing the same payment. Try again in a moment."]] };

    private static BankDebitResult Refused(BankDebitVerdict verdict)
        => verdict.IsAllowed ? new BankDebitResult() : Refused(verdict.Reason, verdict.Failure, verdict.AuthorizationId);

    private static BankDebitResult Refused(string reason, BankDebitFailure failure, string authorizationId = null)
        => new() { Errors = [reason], Failure = failure, AuthorizationId = authorizationId };

    private async Task<ILocker> LockAsync(string key)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(key, _lockTimeout, _lockExpiration);

        return locked ? locker : null;
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private static string Money(decimal amount)
        => CurrencyScale.FormatForDisplay(amount, BankDebitsConstants.Currency, CultureInfo.CurrentCulture) + " " + BankDebitsConstants.Currency;

    private static string Trimmed(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
