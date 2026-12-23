using System.Globalization;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Takes in returns and notices of change. One import runs at a time and is saved as a whole, and each return or notice
/// is known by the entry it is about, its code and what else its line says, so importing a file twice changes nothing. A
/// line counts as the bank's answer about a file only when everything in it fits one payment of the file.
/// </summary>
public sealed class AchReturnService : IAchReturnService
{
    private const int ReceivingDfiLength = 8;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IAchReturnItemStore _items;
    private readonly IAchOriginatedFileStore _files;
    private readonly IAchOriginatedEntryStore _entries;
    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly ISensitiveValueProtector _protector;
    private readonly IAchFileReader _reader;
    private readonly IAchReturnClassifier _classifier;
    private readonly IBankingCalendar _calendar;
    private readonly IEnumerable<IAchFileTransport> _transports;
    private readonly IEnumerable<IAchEntryHandler> _handlers;
    private readonly IEnumerable<IAchOriginationObserver> _observers;
    private readonly ISiteService _siteService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchReturnService"/> class.
    /// </summary>
    /// <param name="items">The returns and notices.</param>
    /// <param name="files">The files sent.</param>
    /// <param name="entries">The entries sent.</param>
    /// <param name="profiles">The originator profiles.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Changes account numbers.</param>
    /// <param name="protector">Protects the corrected data of a notice.</param>
    /// <param name="reader">Reads the Nacha format.</param>
    /// <param name="classifier">Says what to do next with a return.</param>
    /// <param name="calendar">The banking days.</param>
    /// <param name="transports">The ways files come from the bank.</param>
    /// <param name="handlers">The features entries belong to.</param>
    /// <param name="observers">Those who hear of returns.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="httpContextAccessor">The signed-in person.</param>
    /// <param name="locks">The locks.</param>
    /// <param name="session">The unit of work.</param>
    /// <param name="localClock">The site's local time.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchReturnService(
        IAchReturnItemStore items,
        IAchOriginatedFileStore files,
        IAchOriginatedEntryStore entries,
        INamedCatalog<AchOriginatorProfile> profiles,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        ISensitiveValueProtector protector,
        IAchFileReader reader,
        IAchReturnClassifier classifier,
        IBankingCalendar calendar,
        IEnumerable<IAchFileTransport> transports,
        IEnumerable<IAchEntryHandler> handlers,
        IEnumerable<IAchOriginationObserver> observers,
        ISiteService siteService,
        IHttpContextAccessor httpContextAccessor,
        IDistributedLock locks,
        ISession session,
        ILocalClock localClock,
        IClock clock,
        ILogger<AchReturnService> logger,
        IStringLocalizer<AchReturnService> stringLocalizer)
    {
        _items = items;
        _files = files;
        _entries = entries;
        _profiles = profiles;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _protector = protector;
        _reader = reader;
        _classifier = classifier;
        _calendar = calendar;
        _transports = transports;
        _handlers = handlers;
        _observers = observers;
        _siteService = siteService;
        _httpContextAccessor = httpContextAccessor;
        _locks = locks;
        _session = session;
        _localClock = localClock;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public Task<AchReturnImportResult> ImportAsync(AchReturnImportRequest request, CancellationToken cancellationToken = default)
        => ImportAsync(request, isFromBank: false, cancellationToken);

    private async Task<AchReturnImportResult> ImportAsync(AchReturnImportRequest request, bool isFromBank, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var file = _reader.ReadReturns(request.Content ?? string.Empty);
        var import = new Import
        {
            Access = request.Access ?? SourceAccessFilter.Unrestricted,
            ApplyNotices = request.ApplyNotices,
            IsFromBank = isFromBank,
            FileName = string.IsNullOrWhiteSpace(request.FileName) ? null : request.FileName.Trim(),
        };
        var result = import.Result;

        foreach (var problem in file.Problems)
        {
            import.Add(problem.Describe(S));
        }

        import.AddUnlisted(file.MoreProblems);

        if (file.Returns.Count == 0 && file.Notices.Count == 0)
        {
            import.Add(S["The file has no return and no notice of change."]);
            await FinishAsync(import, cancellationToken);

            return result;
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(AchFileLockKeys.Returns, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            import.Add(S["Another file of returns is being imported. Try again in a moment."]);

            return result;
        }

        await using (locker)
        {
            // Nobody sends, reopens or rejects a file while what the bank sent back about it is recorded. The entries are
            // read only once their files are locked.
            var traceNumbers = file.Returns.Select(entry => entry.OriginalTraceNumber)
                .Concat(file.Notices.Select(notice => notice.OriginalTraceNumber))
                .Where(traceNumber => !string.IsNullOrEmpty(traceNumber))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            await using var fileLocks = await LockFilesAsync(await _entries.ListFileIdsAsync(traceNumbers, cancellationToken));

            if (fileLocks is null)
            {
                import.Add(S["A bank file these lines are about is being sent or changed. Try again in a moment."]);

                return result;
            }

            import.Hash = AchContentHash.Compute(request.Content);
            import.NoticeDueDate = await NoticeDueDateAsync();

            foreach (var entry in file.Returns)
            {
                await ImportReturnAsync(entry, import, cancellationToken);
            }

            foreach (var notice in file.Notices)
            {
                await ImportNoticeAsync(notice, import, cancellationToken);
            }

            await FinishAsync(import, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<AchReturnImportResult> ReceiveAsync(bool applyNotices, CancellationToken cancellationToken = default)
    {
        var total = new AchReturnImportResult { Completed = true };

        foreach (var profile in (await _profiles.GetAllAsync(cancellationToken)).Where(profile => profile.IsEnabled && !string.IsNullOrEmpty(profile.TransportName)).ToList())
        {
            if (_transports.FirstOrDefault(entry => string.Equals(entry.Name, profile.TransportName, StringComparison.Ordinal)) is not { } transport)
            {
                continue;
            }

            var originator = AchTransportOriginators.Of(profile, string.IsNullOrEmpty(profile.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(profile.BankAccountId, cancellationToken));

            foreach (var file in await ReadWaitingAsync(transport, originator, total, cancellationToken))
            {
                var result = await ImportAsync(new AchReturnImportRequest
                {
                    Content = Encoding.ASCII.GetString(file.Content ?? []),
                    FileName = file.FileName,
                    ApplyNotices = applyNotices,
                }, isFromBank: true, cancellationToken);

                total.Returned += result.Returned;
                total.Corrected += result.Corrected;
                total.AccountsToCheck += result.AccountsToCheck;
                total.Pending += result.Pending;
                total.NeedsReview += result.NeedsReview;
                total.Unmatched += result.Unmatched;
                total.AlreadyImported += result.AlreadyImported;

                foreach (var problem in result.Problems)
                {
                    total.AddProblem(problem);
                }

                total.MoreProblems += result.MoreProblems;
                total.Items.AddRange(result.Items);

                // Only a file whose returns are saved is taken from the bank; the others are read again next time.
                if (result.Completed)
                {
                    await AcknowledgeAsync(transport, originator, file, cancellationToken);
                }
                else
                {
                    total.Completed = false;
                }
            }
        }

        return total;
    }

    // A bank that can't be reached does not keep the files of the others from being read.
    private async Task<IReadOnlyList<AchIncomingFile>> ReadWaitingAsync(IAchFileTransport transport, AchTransportOriginator originator, AchReturnImportResult total, CancellationToken cancellationToken)
    {
        try
        {
            return await transport.ReceiveAsync(originator, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The files the bank sent back to the ACH originator {OriginatorId} could not be read.", originator.Id);
            total.Completed = false;
            total.AddProblem(S["The files the bank sent back to {0} could not be read. They are read again next time.", originator.Name]);

            return [];
        }
    }

    // The returns are saved: when the transport can't record it, the file comes again and changes nothing.
    private async Task AcknowledgeAsync(IAchFileTransport transport, AchTransportOriginator originator, AchIncomingFile file, CancellationToken cancellationToken)
    {
        try
        {
            await transport.AcknowledgeAsync(originator, file, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "An imported file of the ACH originator {OriginatorId} could not be acknowledged. It is read again next time.", originator.Id);
        }
    }

    /// <inheritdoc />
    public async Task<AchReturnItem> ApplyNoticeAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        var (_, item) = await ChangeAsync(id, access, async (notice, token) =>
        {
            if (notice.Kind != AchReturnItemKind.NoticeOfChange || notice.Status != AchReturnItemStatus.Pending)
            {
                return false;
            }

            await ApplyAsync(notice, await FindEntryAsync(notice, token), token);

            return true;
        }, cancellationToken);

        return item;
    }

    /// <inheritdoc />
    public async Task<int> ApplyPendingNoticesAsync(CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var id in await _items.ListPendingIdsAsync(cancellationToken))
        {
            if (await ApplyNoticeAsync(id, SourceAccessFilter.Unrestricted, cancellationToken) is { Status: AchReturnItemStatus.Applied })
            {
                count++;
            }
        }

        return count;
    }

    /// <inheritdoc />
    public async Task<AchReturnItem> RetryAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        var (_, item) = await ChangeAsync(id, access, async (waiting, token) =>
        {
            if (!WaitsToRetry(waiting))
            {
                return false;
            }

            // The bank, the amount and the account were checked when it was imported.
            if (await FindEntryAsync(waiting, token) is not { } entry)
            {
                waiting.CanRetry = false;
                Review(waiting, S["The payment no longer exists."]);

                return true;
            }

            if (await FindUnsentFileAsync(entry, token) is not null || (waiting.Kind == AchReturnItemKind.Return && !_handlers.Any(handler => handler.OwnerKind == entry.OwnerKind)))
            {
                return false;
            }

            await AcceptAsync(waiting, entry, [], token);

            switch (waiting.Kind)
            {
                case AchReturnItemKind.Return:
                    await CloseReturnedAsync(waiting, entry, token);

                    break;
                case AchReturnItemKind.NoticeOfChange:
                    await HoldNoticeAsync(waiting, entry, apply: false, token);

                    break;
                default:
                    ReviewDispute(waiting);

                    break;
            }

            return true;
        }, cancellationToken);

        return item;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedEntry>> ListPaymentsAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        access ??= SourceAccessFilter.Unrestricted;

        return !string.IsNullOrEmpty(id) && await _items.FindByIdAsync(id, cancellationToken) is { } item && access.Allows(item.SourceKind, item.AccessScope)
            ? await FindPaymentsAsync(item, access, cancellationToken)
            : [];
    }

    /// <inheritdoc />
    public async Task<AchReturnActionResult> ApplyToPaymentAsync(string id, string ownerId, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        access ??= SourceAccessFilter.Unrestricted;

        string problem = null;
        var (changed, item) = await ChangeAsync(id, access, async (waiting, token) =>
        {
            if ((await FindPaymentsAsync(waiting, access, token)).FirstOrDefault(payment => payment.OwnerId == ownerId) is not { } entry)
            {
                problem = S["The return can't be applied to this payment any more. It may be settled, or the payment returned."];

                return false;
            }

            if (await FindUnsentFileAsync(entry, token) is { } unsent)
            {
                problem = S["The bank file {0} of the payment is not recorded as sent. Mark the file sent first.", unsent.FileName];

                return false;
            }

            if (_handlers.FirstOrDefault(handler => handler.OwnerKind == entry.OwnerKind) is null)
            {
                problem = S["The feature the payment belongs to is off. Turn it on, then try the return again."];

                return false;
            }

            Describe(waiting, entry);
            Reopen(waiting);
            waiting.NotReturned.Remove(entry.OwnerId);
            await AcceptAsync(waiting, entry, [], token);
            await CloseReturnedAsync(waiting, entry, token);

            return true;
        }, cancellationToken);

        return item switch
        {
            null => new AchReturnActionResult(false, null, S["The return no longer exists."]),
            { Status: AchReturnItemStatus.Applied } when changed => new AchReturnActionResult(true, item),
            _ => new AchReturnActionResult(false, item, problem ?? (changed ? item.Note : S["Someone else is changing it. Try again in a moment."])),
        };
    }

    // The bank returns a payment once, and only while its file counts: those are the ones a person can choose from. A
    // dishonored or contested return never changes a payment.
    private async Task<IReadOnlyList<AchOriginatedEntry>> FindPaymentsAsync(AchReturnItem item, SourceAccessFilter access, CancellationToken cancellationToken)
    {
        if (item.Kind != AchReturnItemKind.Return || item.Status is not (AchReturnItemStatus.NeedsReview or AchReturnItemStatus.Unmatched or AchReturnItemStatus.Reviewed))
        {
            return [];
        }

        return [.. (await FindByTraceNumberAsync(item.TraceNumber, cancellationToken))
            .Where(entry => access.Allows(entry.SourceKind, entry.AccessScope)
                && (item.LineIsDebit is null || entry.IsDebit == item.LineIsDebit)
                && IsOpen(entry)
                && !AchReturnHolds.IsFromBefore(item.ReceivedUtc, entry.CreatedUtc))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedEntry>> ListHeldPaymentsAsync(string id, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        access ??= SourceAccessFilter.Unrestricted;

        return !string.IsNullOrEmpty(id) && await _items.FindByIdAsync(id, cancellationToken) is { } item && access.Allows(item.SourceKind, item.AccessScope)
            ? [.. (await FindHeldAsync(item, cancellationToken)).Where(entry => access.Allows(entry.SourceKind, entry.AccessScope))]
            : [];
    }

    /// <inheritdoc />
    public async Task<AchReturnActionResult> ConfirmNotReturnedAsync(string id, IReadOnlyCollection<string> ownerIds, string note, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownerIds);

        access ??= SourceAccessFilter.Unrestricted;

        string problem = null;
        var (changed, item) = await ChangeAsync(id, access, async (named, token) =>
        {
            var held = await FindHeldAsync(named, token);
            var confirmed = ownerIds.Distinct(StringComparer.Ordinal).ToList();

            // The person's word is about the payments they saw and may act on, and about no other.
            if (confirmed.Count == 0 || confirmed.Exists(ownerId => !held.Any(entry => entry.OwnerId == ownerId && access.Allows(entry.SourceKind, entry.AccessScope))))
            {
                problem = S["The return or its payment changed meanwhile. Look at it again."];

                return false;
            }

            named.NotReturned.AddRange(confirmed);
            named.CanRetry = false;
            named.Note = string.IsNullOrWhiteSpace(note) ? named.Note : note.Trim();

            // It stays open while it can be about another payment.
            if (held.All(entry => named.NotReturned.Contains(entry.OwnerId)))
            {
                Close(named, AchReturnItemStatus.Reviewed, named.Note);
            }

            return true;
        }, cancellationToken);

        return item is null
            ? new AchReturnActionResult(false, null, S["The return no longer exists."])
            : new AchReturnActionResult(changed, item, changed ? null : problem ?? S["Someone else is changing it. Try again in a moment."]);
    }

    private async Task<IReadOnlyList<AchOriginatedEntry>> FindHeldAsync(AchReturnItem item, CancellationToken cancellationToken)
        => [.. (await FindByTraceNumberAsync(item.TraceNumber, cancellationToken)).Where(entry => IsOpen(entry) && AchReturnHolds.Holds(item, entry.OwnerId, entry.IsDebit, entry.CreatedUtc))];

    /// <inheritdoc />
    public async Task<bool> ReviewAsync(string id, string note, SourceAccessFilter access, CancellationToken cancellationToken = default)
    {
        var (changed, _) = await ChangeAsync(id, access, (item, _) =>
        {
            // One that was answered for a part of its payments stays open for whoever may answer for the others.
            if (item.Status is AchReturnItemStatus.Applied or AchReturnItemStatus.Reviewed || item.NotReturned.Count > 0)
            {
                return Task.FromResult(false);
            }

            Close(item, AchReturnItemStatus.Reviewed, string.IsNullOrWhiteSpace(note) ? item.Note : note.Trim());

            return Task.FromResult(true);
        }, cancellationToken);

        return changed;
    }

    // One change at a time, from a fresh read to the commit, under the lock an import holds too.
    private async Task<(bool Changed, AchReturnItem Item)> ChangeAsync(string id, SourceAccessFilter access, Func<AchReturnItem, CancellationToken, Task<bool>> change, CancellationToken cancellationToken)
    {
        access ??= SourceAccessFilter.Unrestricted;

        if (string.IsNullOrEmpty(id))
        {
            return (false, null);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(AchFileLockKeys.Returns, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            var current = await _items.FindByIdAsync(id, cancellationToken);

            return (false, current is not null && access.Allows(current.SourceKind, current.AccessScope) ? current : null);
        }

        await using (locker)
        {
            var item = await _items.ReloadAsync(id, cancellationToken);

            if (item is null || !access.Allows(item.SourceKind, item.AccessScope))
            {
                return (false, null);
            }

            // Every file with a payment the item can be about, whether or not it is known to be the one the bank means.
            await using var fileLock = await LockFilesAsync([item.FileId, .. await _entries.ListFileIdsAsync([item.TraceNumber], cancellationToken)]);

            if (fileLock is null)
            {
                return (false, item);
            }

            if (!await change(item, cancellationToken))
            {
                return (false, item);
            }

            await _items.UpdateAsync(item, cancellationToken);
            await NotifyAsync(item, isNew: false, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            return (true, item);
        }
    }

    private Task<ILocker> LockFilesAsync(IEnumerable<string> fileIds)
        => _locks.LockAllAsync(fileIds.Where(id => !string.IsNullOrEmpty(id)).Select(AchFileLockKeys.File), _lockTimeout, _lockExpiration);

    // The line is about the payment. Whatever the bank sends back about one, it processed the file the payment is in: the
    // file counts as sent, and is never sent again or rejected.
    private async Task AcceptAsync(AchReturnItem item, AchOriginatedEntry entry, HashSet<string> answeredFileIds, CancellationToken cancellationToken)
    {
        item.IsAnswer = true;
        item.FileId = entry.FileId;
        item.CanRetry = false;

        var fileId = entry.FileId;

        if (string.IsNullOrEmpty(fileId) || !answeredFileIds.Add(fileId) || await _files.ReloadAsync(fileId, cancellationToken) is not { ProcessedUtc: null } file)
        {
            return;
        }

        var becameSent = AchFileAnswer.Record(file, _clock.UtcNow);

        await _files.UpdateAsync(file, cancellationToken);

        if (!becameSent)
        {
            return;
        }

        var (name, id) = AchOriginationActor.Of(_httpContextAccessor);
        var change = new AchFileChange
        {
            File = file,
            Kind = AchFileChangeKind.Transmitted,
            Actor = name,
            ActorId = id,
        };

        foreach (var observer in _observers)
        {
            await observer.OnFileChangedAsync(change, cancellationToken);
        }
    }

    // The features whose payments are in the files hear of every import, and the log keeps what a person must look at,
    // also when the file returned no payment: a cut file, or one that only disputes an earlier return.
    private async Task FinishAsync(Import import, CancellationToken cancellationToken)
    {
        var result = import.Result;

        if (result.Problems.Count > 0 && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning(
                "The ACH file of returns '{FileName}' has {Count} problems. The first ones are: {Problems}",
                import.FileName.SanitizeLogValue(),
                result.Problems.Count + result.MoreProblems,
                string.Join(" ", result.Problems).SanitizeLogValue());
        }

        var actor = AchOriginationActor.Of(_httpContextAccessor).Name;

        foreach (var handler in _handlers)
        {
            await handler.ImportedAsync(import.For(handler.OwnerKind), actor, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);
        result.Completed = true;
    }

    private async Task ImportReturnAsync(AchReturn entry, Import import, CancellationToken cancellationToken)
    {
        var kind = entry.Kind switch
        {
            AchReturnKind.Return => AchReturnItemKind.Return,
            AchReturnKind.Contested => AchReturnItemKind.ContestedReturn,
            _ => AchReturnItemKind.DishonoredReturn,
        };

        if (string.IsNullOrEmpty(entry.OriginalTraceNumber) || string.IsNullOrEmpty(entry.ReturnCode))
        {
            import.Add(S["A return without a trace number or a code was skipped."]);

            return;
        }

        var line = Line.Of(entry.OriginalReceivingDfi, entry.Entry);
        var alike = (await _items.ListAboutAsync(kind, entry.OriginalTraceNumber, entry.ReturnCode, cancellationToken)).Where(line.IsLineOf).ToList();
        var (known, isUnclear) = await FindKnownAsync(alike, entry.AddendaTraceNumber, line.IsDebit, import.Hash, cancellationToken);

        if (known is not null && !CanMatchAgain(known))
        {
            import.Result.AlreadyImported++;

            return;
        }

        var (match, several, otherDirection) = await MatchAsync(entry.OriginalTraceNumber, line.IsDebit, known?.ReceivedUtc ?? default, import.Access, cancellationToken);

        if (IsAnswered(known, match))
        {
            import.Result.AlreadyImported++;

            return;
        }

        var misfit = match is null ? null : await FindMisfitAsync(line, match, several, checkAmount: true, cancellationToken);

        // Returned before returns were recorded one by one.
        if (known is null && match is not null && misfit is null && kind == AchReturnItemKind.Return && match.ReturnCode == entry.ReturnCode)
        {
            import.Result.AlreadyImported++;

            return;
        }

        var waited = known is not null && WaitsToRetry(known);
        var item = known ?? NewItem(kind, entry.OriginalTraceNumber, entry.ReturnCode, line, import);

        Reopen(item);
        item.BankTraceNumber = entry.AddendaTraceNumber;
        item.Action = _classifier.Classify(entry.ReturnCode).Action.ToString();
        item.Information = string.IsNullOrWhiteSpace(entry.AddendaInformation) ? null : entry.AddendaInformation.Trim();

        if (match is null)
        {
            MarkUnmatched(item, otherDirection, import);
        }
        else
        {
            Describe(item, match);

            if (misfit is not null)
            {
                Review(item, misfit);
            }
            else if (isUnclear)
            {
                Review(item, SeenBefore(await FindUnsentFileAsync(match, cancellationToken)));
            }
            else if (await FindUnsentFileAsync(match, cancellationToken) is { } unsent)
            {
                HoldUntilSent(item, unsent);
            }
            else
            {
                await AcceptAsync(item, match, import.AnsweredFileIds, cancellationToken);

                if (kind == AchReturnItemKind.Return)
                {
                    await CloseReturnedAsync(item, match, cancellationToken);
                }
                else
                {
                    ReviewDispute(item);
                }
            }
        }

        await SaveItemAsync(item, known is null, waited, import, cancellationToken);
    }

    // The trace number found the payment; what else the line says tells whether it is the one the bank means. Until that is
    // sure, the line proves nothing about the payment's file.
    private async Task<string> FindMisfitAsync(Line line, AchOriginatedEntry match, bool several, bool checkAmount, CancellationToken cancellationToken)
    {
        if (several)
        {
            return S["More than one payment has the trace number."];
        }

        // The account, when it still has the numbers the payment went to.
        var account = string.IsNullOrEmpty(match.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(match.BankAccountId, cancellationToken);

        if (account is not null && (account.NumberChangedUtc > match.CreatedUtc || !WentTo(match, account)))
        {
            account = null;
        }

        if (!IsSameBank(line.Bank, string.IsNullOrEmpty(match.RoutingNumber) ? account?.RoutingNumber : match.RoutingNumber))
        {
            return S["The bank names another bank than the payment went to."];
        }

        if (checkAmount && line.Amount is { } amount && amount != match.Amount)
        {
            return S["The bank names another amount than the payment's."];
        }

        return IsSameAccount(line, match, account)
            ? null
            : S["The bank names another account number than the payment went to."];
    }

    // A bank that leaves the number out, or sends only its last digits, is believed as far as it goes.
    private bool IsSameAccount(Line line, AchOriginatedEntry match, Banking.Models.BankAccount account)
    {
        if (line.AccountDigits is not { } digits)
        {
            return true;
        }

        if (line.HasWholeAccountNumber && account is not null)
        {
            return _bankAccountService.HasNumbers(account, null, digits);
        }

        // The account has other numbers now, or is gone: the last digits of those the payment went to are all that is kept.
        var known = match.AccountNumberLastFour ?? string.Empty;
        var length = Math.Min(digits.Length, known.Length);

        return length == 0 || string.CompareOrdinal(digits, digits.Length - length, known, known.Length - length, length) == 0;
    }

    // A file nobody sent, claimed or downloaded can't be at the bank, so what the bank sent back is about something else, or
    // someone forgot to record that the file went out. A person says which.
    private async Task<AchOriginatedFile> FindUnsentFileAsync(AchOriginatedEntry entry, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(entry.FileId)
            && await _files.FindByIdAsync(entry.FileId, cancellationToken) is { Status: AchFileStatus.Created, DownloadedUtc: null, ClaimToken: null, ProcessedUtc: null } file
                ? file
                : null;

    private void HoldUntilSent(AchReturnItem item, AchOriginatedFile file)
    {
        Review(item, S["The bank file {0} of the payment is not recorded as sent or downloaded. If it is at the bank, mark the file sent, then try this again.", file.FileName]);
        item.CanRetry = true;
    }

    // The recorded line a line of the bank is again, among those that say the same about the same entry. When the two can't
    // be told apart and the payment was made or sent after the recorded one was dealt with, the line can be a new one: it is
    // recorded by itself, for a person to look at.
    private async Task<(AchReturnItem Known, bool IsUnclear)> FindKnownAsync(List<AchReturnItem> alike, string bankTraceNumber, bool? isDebit, string hash, CancellationToken cancellationToken)
    {
        if (alike.Find(item => IsSameLine(item, bankTraceNumber, hash)) is { } same)
        {
            return (same, false);
        }

        // Two returns with trace numbers of their own are two. A notice the bank repeats asks for the same change once more.
        var similar = alike.Where(item => item.Kind == AchReturnItemKind.NoticeOfChange || !HasTrace(item.BankTraceNumber) || !HasTrace(bankTraceNumber)).ToList();

        if (similar.Count == 0)
        {
            return (null, false);
        }

        // Whoever imports it: a payment they may not see waits as well.
        var entries = (await FindByTraceNumberAsync(similar[0].TraceNumber, cancellationToken)).Where(entry => !entry.IsRejected && (isDebit is null || entry.IsDebit == isDebit)).ToList();

        foreach (var item in similar)
        {
            if (!await IsOlderThanAnyAsync(item, entries, cancellationToken))
            {
                return (item, false);
            }
        }

        return (null, true);
    }

    // The bank gives each return a trace number of its own. Without one, the same file has the same lines.
    private static bool IsSameLine(AchReturnItem item, string bankTraceNumber, string hash)
        => HasTrace(item.BankTraceNumber) && HasTrace(bankTraceNumber)
            ? string.Equals(item.BankTraceNumber.Trim(), bankTraceNumber.Trim(), StringComparison.Ordinal)
            : string.Equals(item.ImportHash, hash, StringComparison.Ordinal);

    private static bool HasTrace(string traceNumber)
        => !string.IsNullOrEmpty(traceNumber?.Trim(' ', '0'));

    private async Task<bool> IsOlderThanAnyAsync(AchReturnItem item, List<AchOriginatedEntry> entries, CancellationToken cancellationToken)
    {
        foreach (var entry in entries)
        {
            if (AchReturnHolds.IsFromBefore(item.ReceivedUtc, entry.CreatedUtc)
                || ((item.Status == AchReturnItemStatus.Reviewed || item.NotReturned.Contains(entry.OwnerId))
                    && await FindSentUtcAsync(entry, cancellationToken) is { } sent
                    && (item.ClosedUtc is not { } closed || sent > closed)))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<DateTime?> FindSentUtcAsync(AchOriginatedEntry entry, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(entry.FileId) && await _files.FindByIdAsync(entry.FileId, cancellationToken) is { } file
            ? file.TransmittedUtc ?? file.DownloadedUtc ?? file.TransmissionStartedUtc
            : entry.CreatedUtc;

    // A person must answer this one even when the payment's file is also not recorded as sent: marking the file sent says
    // nothing about which payment the bank means, so it can't be tried again without the question.
    private string SeenBefore(AchOriginatedFile unsent)
        => unsent is null
            ? S["The bank sent the same before this payment was sent, so this may be the earlier one again. Ask the bank which payment it means."]
            : S["The bank sent the same before this payment was made, so this may be the earlier one again. The bank file {0} of the payment is not recorded as sent either. Ask the bank which payment it means.", unsent.FileName];

    // One nobody found a payment for, whatever a person noted about it, is looked at again: the person may not have been
    // allowed to see the payment.
    private static bool CanMatchAgain(AchReturnItem item)
        => item.Status == AchReturnItemStatus.Unmatched
            || WaitsToRetry(item)
            || (item.Status == AchReturnItemStatus.Reviewed && string.IsNullOrEmpty(item.OwnerId));

    // Someone who may not see its payment, or for whom no payment has the trace number, learns nothing new about one that
    // is reviewed or that already has its payment, so it stays as it is. So does one a person answered for the payment.
    private static bool IsAnswered(AchReturnItem known, AchOriginatedEntry match)
        => known is not null
            && (match is null
                ? known.Status == AchReturnItemStatus.Reviewed || !string.IsNullOrEmpty(known.OwnerId)
                : known.NotReturned.Contains(match.OwnerId));

    private static bool IsOpen(AchOriginatedEntry entry)
        => !entry.IsRejected && string.IsNullOrEmpty(entry.ReturnCode);

    private static bool WaitsToRetry(AchReturnItem item)
        => item.Status == AchReturnItemStatus.NeedsReview && item.CanRetry;

    private async Task CloseReturnedAsync(AchReturnItem item, AchOriginatedEntry match, CancellationToken cancellationToken)
    {
        item.CanRetry = false;

        if (match.IsRejected)
        {
            Review(item, S["The payment's file was marked rejected or not sent, and the bank returned the payment."]);

            return;
        }

        if (!string.IsNullOrEmpty(match.ReturnCode))
        {
            Review(item, S["The payment was already returned with the code {0}.", match.ReturnCode]);

            return;
        }

        if (_handlers.FirstOrDefault(handler => handler.OwnerKind == match.OwnerKind) is not { } handler)
        {
            Review(item, S["The feature the payment belongs to is off. Turn it on, then try the return again."]);
            item.CanRetry = true;

            return;
        }

        if (await handler.ReturnAsync(match, item, cancellationToken) is { } refusal)
        {
            Review(item, refusal);

            return;
        }

        match.ReturnCode = item.Code;
        match.ReturnedUtc = _clock.UtcNow;

        if (string.IsNullOrEmpty(match.ItemId))
        {
            match.ItemId = UniqueId.GenerateId();
            await _entries.CreateAsync(match, cancellationToken);
        }
        else
        {
            await _entries.UpdateAsync(match, cancellationToken);
        }

        item.EntryId = match.ItemId;
        Close(item, AchReturnItemStatus.Applied, null);
    }

    private async Task ImportNoticeAsync(AchNotificationOfChange notice, Import import, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(notice.OriginalTraceNumber) || string.IsNullOrEmpty(notice.ChangeCode))
        {
            import.Add(S["A notice of change without a trace number or a code was skipped."]);

            return;
        }

        // The corrected data can be an account number, so two notices are told apart by reading it, never by a stored
        // hash of it.
        var line = Line.Of(notice.OriginalReceivingDfi, notice.Entry);
        var alike = (await _items.ListAboutAsync(AchReturnItemKind.NoticeOfChange, notice.OriginalTraceNumber, notice.ChangeCode, cancellationToken))
            .Where(item => line.IsLineOf(item) && string.Equals(ReadCorrectedData(item), Trimmed(notice.CorrectedData), StringComparison.Ordinal))
            .ToList();
        var (known, isUnclear) = await FindKnownAsync(alike, notice.AddendaTraceNumber, line.IsDebit, import.Hash, cancellationToken);

        if (known is not null && !CanMatchAgain(known))
        {
            import.Result.AlreadyImported++;

            return;
        }

        var (match, several, otherDirection) = await MatchAsync(notice.OriginalTraceNumber, line.IsDebit, known?.ReceivedUtc ?? default, import.Access, cancellationToken);

        if (IsAnswered(known, match))
        {
            import.Result.AlreadyImported++;

            return;
        }

        var waited = known is not null && WaitsToRetry(known);
        var item = known ?? NewItem(AchReturnItemKind.NoticeOfChange, notice.OriginalTraceNumber, notice.ChangeCode, line, import);

        Reopen(item);
        item.BankTraceNumber = notice.AddendaTraceNumber;
        item.DueDate = import.NoticeDueDate;
        item.IsFromBank |= import.IsFromBank;

        if (known is null && Trimmed(notice.CorrectedData) is { } data)
        {
            item.CorrectedData = _protector.Protect(AchOriginationConstants.CorrectedDataPurpose, data);
        }

        if (match is null)
        {
            MarkUnmatched(item, otherDirection, import);
        }
        else
        {
            Describe(item, match);

            if (await FindMisfitAsync(line, match, several, checkAmount: false, cancellationToken) is { } misfit)
            {
                Review(item, misfit);
            }
            else if (isUnclear)
            {
                Review(item, SeenBefore(await FindUnsentFileAsync(match, cancellationToken)));
            }
            else if (await FindUnsentFileAsync(match, cancellationToken) is { } unsent)
            {
                HoldUntilSent(item, unsent);
            }
            else
            {
                await AcceptAsync(item, match, import.AnsweredFileIds, cancellationToken);
                await HoldNoticeAsync(item, match, import.ApplyNotices, cancellationToken);
            }
        }

        await SaveItemAsync(item, known is null, waited, import, cancellationToken);
    }

    // A notice about the payment it names waits to be applied, or is applied at once.
    private async Task HoldNoticeAsync(AchReturnItem item, AchOriginatedEntry entry, bool apply, CancellationToken cancellationToken)
    {
        if (_reader.ReadCorrection(item.Code, ReadCorrectedData(item)) is not { ChangesAccount: true })
        {
            Review(item, S["This site does not apply the notice of change {0}. Change the bank account by hand.", item.Code]);
        }
        else if (apply)
        {
            await ApplyAsync(item, entry, cancellationToken);
        }
        else
        {
            item.Status = AchReturnItemStatus.Pending;
            item.Note = null;
        }
    }

    private async Task ApplyAsync(AchReturnItem item, AchOriginatedEntry entry, CancellationToken cancellationToken)
    {
        var account = string.IsNullOrEmpty(entry?.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(entry.BankAccountId, cancellationToken);

        if (account is null)
        {
            Review(item, S["The bank account the payment went to no longer exists."]);

            return;
        }

        if (ReadCorrectedData(item) is not { } data || _reader.ReadCorrection(item.Code, data) is not { ChangesAccount: true } correction)
        {
            Review(item, S["The corrected data can't be read on this site. Change the bank account by hand."]);

            return;
        }

        var kind = AchBankAccountKinds.FromAchAccountType(correction.AccountType);

        // The correction is for the numbers the payment was sent to. When the account has others since, it changes
        // nothing, unless the account already has what the bank asks for.
        if (account.NumberChangedUtc > entry.CreatedUtc || !WentTo(entry, account))
        {
            if (_bankAccountService.HasNumbers(account, correction.RoutingNumber, correction.AccountNumber) && (kind is null || kind == account.Kind))
            {
                KeepAccountStatus(item, account);
                Close(item, AchReturnItemStatus.Applied, S["The bank account already had the corrected details."]);
            }
            else
            {
                Review(item, S["The bank account's numbers changed since the payment was sent, so the correction may not be for the new ones."]);
            }

            return;
        }

        var before = account.Corrections.LastOrDefault();

        if (_bankAccountService.ApplyCorrection(account, correction.RoutingNumber, correction.AccountNumber, kind) is { Count: > 0 } errors)
        {
            Review(item, S["The corrected numbers were refused: {0}", string.Join(" ", errors.Select(error => error.Message))]);

            return;
        }

        if (account.Corrections.LastOrDefault() is { } applied && applied != before)
        {
            applied.IsFromBank = item.IsFromBank;

            // Whoever imports a file can write one, with a number of their own. The site only knows that a correction is the
            // bank's when it fetched the file itself.
            if (applied.NumbersChanged && !item.IsFromBank)
            {
                account.NeedsCheckBeforePayout = true;
            }

            // The bank warrants its correction, so an account that pays the business, or that small deposits check, goes on.
            // One the business sends its own money to is checked again before more goes there.
            if (!entry.IsDebit && !AccountCheckAmounts.AreHidden(entry.SourceKind))
            {
                _bankAccountService.TrySetStatus(account, BankAccountStatus.Unverified, S["The bank corrected the account."]);
            }
        }

        await _bankAccounts.UpdateAsync(account, cancellationToken: cancellationToken);
        KeepAccountStatus(item, account);
        Close(item, AchReturnItemStatus.Applied, null);
    }

    private static void KeepAccountStatus(AchReturnItem item, BankAccount account)
    {
        item.AccountStatus = account.Status;
        item.NeedsAccountCheck = !account.CanReceivePayments();
    }

    private static bool WentTo(AchOriginatedEntry entry, Banking.Models.BankAccount account)
        => (string.IsNullOrEmpty(entry.RoutingNumber) || string.Equals(entry.RoutingNumber, account.RoutingNumber, StringComparison.Ordinal))
            && (string.IsNullOrEmpty(entry.AccountNumberLastFour) || string.Equals(entry.AccountNumberLastFour, Banking.Models.BankAccountNumbers.LastDigits(account), StringComparison.Ordinal));

    // Whether the entry the bank sends back took money, or null when its record can't be read.
    private static bool? IsDebit(AchEntryDetail entry)
        => entry?.TransactionCode switch
        {
            { } code when AchTransactionCodes.IsDebit(code) => true,
            { } code when AchTransactionCodes.IsCredit(code) => false,
            _ => null,
        };

    // An entry of a source the person may not act on reads as one the site doesn't have. Someone who may imports the file
    // again and it matches. An older file can carry an offset with the trace number of a payment, so an entry that goes the
    // other way than the one the bank sends back is never the one it means. Neither is one made after the line was received.
    private async Task<(AchOriginatedEntry Entry, bool Several, bool OtherDirection)> MatchAsync(string traceNumber, bool? isDebit, DateTime receivedUtc, SourceAccessFilter access, CancellationToken cancellationToken)
    {
        var allowed = (await FindByTraceNumberAsync(traceNumber, cancellationToken))
            .Where(entry => access.Allows(entry.SourceKind, entry.AccessScope) && !AchReturnHolds.IsFromBefore(receivedUtc, entry.CreatedUtc))
            .ToList();
        var matching = allowed.Where(entry => isDebit is null || entry.IsDebit == isDebit).ToList();
        var live = matching.Where(entry => !entry.IsRejected).ToList();

        return (live.FirstOrDefault() ?? matching.FirstOrDefault(), live.Count > 1, matching.Count == 0 && allowed.Count > 0);
    }

    private async Task<List<AchOriginatedEntry>> FindByTraceNumberAsync(string traceNumber, CancellationToken cancellationToken)
    {
        var found = (await _entries.ListByTraceNumberAsync(traceNumber, cancellationToken)).ToList();

        if (found.Count == 0)
        {
            foreach (var handler in _handlers)
            {
                if (await handler.FindUnregisteredAsync(traceNumber, cancellationToken) is { } entry)
                {
                    found.Add(entry);
                }
            }
        }

        return found;
    }

    private async Task<AchOriginatedEntry> FindEntryAsync(AchReturnItem item, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(item.EntryId))
        {
            return await _entries.FindByIdAsync(item.EntryId, cancellationToken);
        }

        // Only a line that matched an entry comes here, so the item knows which way that entry went.
        var (entry, several, _) = await MatchAsync(item.TraceNumber, item.IsDebit, item.ReceivedUtc, SourceAccessFilter.Unrestricted, cancellationToken);

        return several ? null : entry;
    }

    private AchReturnItem NewItem(AchReturnItemKind kind, string traceNumber, string code, Line line, Import import)
        => new()
        {
            LineBank = line.Bank,
            LineAmount = line.Amount,
            LineAccountLastFour = line.AccountLastFour,
            LineIsDebit = line.IsDebit,
            ItemId = UniqueId.GenerateId(),
            Kind = kind,
            TraceNumber = traceNumber,
            Code = code,
            ImportFileName = import.FileName,
            ImportHash = import.Hash,
            ReceivedUtc = _clock.UtcNow,
        };

    private static void Reopen(AchReturnItem item)
    {
        item.CanRetry = false;
        item.ClosedUtc = null;
        item.ClosedBy = null;
    }

    // The file is named only once the line is known to be about the payment.
    private static void Describe(AchReturnItem item, AchOriginatedEntry entry)
    {
        item.EntryId = entry.ItemId;
        item.FileId = null;
        item.IsAnswer = false;
        item.ProfileId = entry.ProfileId;
        item.SourceKind = entry.SourceKind;
        item.AccessScope = entry.AccessScope;
        item.OwnerKind = entry.OwnerKind;
        item.OwnerId = entry.OwnerId;
        item.IsDebit = entry.IsDebit;
        item.Amount = entry.Amount;
        item.Name = entry.Name;
        item.Note = null;
    }

    private void MarkUnmatched(AchReturnItem item, bool otherDirection, Import import)
    {
        item.Status = AchReturnItemStatus.Unmatched;
        item.Note = otherDirection
            ? S["The payment with the trace number {0} goes the other way than the entry the bank sent back, so it was not changed.", item.TraceNumber]
            : null;
        import.Add(item.Note ?? S["No payment you may act on has the trace number {0}.", item.TraceNumber]);
    }

    // The banks disagree about a return, so whether the money is back is for a person to find out.
    private void ReviewDispute(AchReturnItem item)
        => Review(item, item.Kind == AchReturnItemKind.DishonoredReturn
            ? S["A dishonored return changes no payment. Ask the bank where the money is."]
            : S["A contested return changes no payment. Ask the bank where the money is."]);

    private static void Review(AchReturnItem item, string note)
    {
        item.Status = AchReturnItemStatus.NeedsReview;
        item.Note = note;
    }

    private void Close(AchReturnItem item, AchReturnItemStatus status, string note)
    {
        item.Status = status;
        item.Note = note;
        item.ClosedUtc = _clock.UtcNow;
        item.ClosedBy = AchOriginationActor.Of(_httpContextAccessor).Name;
    }

    private async Task SaveItemAsync(AchReturnItem item, bool isNew, bool wasHeard, Import import, CancellationToken cancellationToken)
    {
        var result = import.Result;

        switch (item.Status)
        {
            case AchReturnItemStatus.Applied when item.Kind == AchReturnItemKind.NoticeOfChange:
                result.Corrected++;
                result.AccountsToCheck += item.NeedsAccountCheck ? 1 : 0;

                break;
            case AchReturnItemStatus.Applied:
                result.Returned++;

                break;
            case AchReturnItemStatus.Pending:
                result.Pending++;

                break;
            case AchReturnItemStatus.NeedsReview:
                result.NeedsReview++;
                import.Add(S["{0} for trace number {1} needs a person: {2}", item.Code, item.TraceNumber, item.Note], item.OwnerKind);

                break;
            default:
                result.Unmatched++;

                break;
        }

        if (isNew)
        {
            await _items.CreateAsync(item, cancellationToken);
        }
        else
        {
            await _items.UpdateAsync(item, cancellationToken);
        }

        result.Items.Add(item);

        // Importing an unmatched one again tells nobody anything new.
        if (isNew || item.Status != AchReturnItemStatus.Unmatched)
        {
            await NotifyAsync(item, isNew: !wasHeard, cancellationToken);
        }
    }

    private async Task NotifyAsync(AchReturnItem item, bool isNew, CancellationToken cancellationToken)
    {
        var (name, id) = AchOriginationActor.Of(_httpContextAccessor);
        var change = new AchReturnItemChange
        {
            Item = item,
            IsNew = isNew,
            Actor = name,
            ActorId = id,
        };

        foreach (var observer in _observers)
        {
            await observer.OnReturnItemChangedAsync(change, cancellationToken);
        }
    }

    private string ReadCorrectedData(AchReturnItem item)
        => item.CorrectedData is { HasValue: true } && _protector.TryUnprotect(AchOriginationConstants.CorrectedDataPurpose, item.CorrectedData, out var data) ? data : null;

    // The leading blanks and the position of each field matter; the padding at the end does not.
    private static string Trimmed(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.TrimEnd();

    // An entry sent before files were recorded has no bank until its file is.
    internal static bool IsSameBank(string lineBank, string routingNumber)
        => string.IsNullOrEmpty(lineBank)
            || string.IsNullOrEmpty(routingNumber)
            || routingNumber.StartsWith(lineBank, StringComparison.Ordinal);

    private async Task<DateOnly> NoticeDueDateAsync()
    {
        var settings = await _siteService.GetSettingsAsync<AchOriginationSettings>();
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return _calendar.AddBusinessDays(today, Math.Max(1, settings.NoticeWindowDays));
    }

    // What a line says about the entry it sends back, besides its trace number. The whole account number stays in here: it
    // is compared, never kept or shown.
    private sealed record Line(string Bank, decimal? Amount, bool? IsDebit, string AccountDigits, bool HasWholeAccountNumber)
    {
        private const int LastDigits = 4;

        public string AccountLastFour => AccountDigits is { Length: > LastDigits } digits ? digits.Substring(digits.Length - LastDigits) : AccountDigits;

        public static Line Of(string receivingDfi, AchEntryDetail entry)
        {
            var bank = (receivingDfi ?? string.Empty).Trim();
            var number = (entry?.AccountNumber ?? string.Empty).Trim();
            var masked = number.LastIndexOfAny(['X', 'x', '*', '#']) + 1;
            var digits = number.Substring(masked).Trim();

            return new Line(
                bank.Length < ReceivingDfiLength ? null : bank.Substring(0, ReceivingDfiLength),
                entry is null ? null : entry.AmountCents / 100m,
                AchReturnService.IsDebit(entry),
                digits.Length == 0 ? null : digits,
                masked == 0);
        }

        // Two lines with the same trace number and code are one only when they say the same about the entry.
        public bool IsLineOf(AchReturnItem item)
            => string.Equals(item.LineBank, Bank, StringComparison.Ordinal)
                && item.LineAmount == Amount
                && item.LineIsDebit == IsDebit
                && string.Equals(item.LineAccountLastFour, AccountLastFour, StringComparison.Ordinal);
    }

    private sealed class Import
    {
        // The first problems of each owner, and how many each has: a file can have one on every line.
        private readonly List<(string OwnerKind, string Message)> _problems = [];
        private readonly Dictionary<string, int> _problemCounts = new(StringComparer.Ordinal);

        public AchReturnImportResult Result { get; } = new();

        public SourceAccessFilter Access { get; init; }

        public bool ApplyNotices { get; init; }

        public bool IsFromBank { get; init; }

        public string FileName { get; init; }

        public HashSet<string> AnsweredFileIds { get; } = new(StringComparer.Ordinal);

        public string Hash { get; set; }

        public DateOnly NoticeDueDate { get; set; }

        // A problem without an owner is one of the file, or of a line no payment was found for.
        public void Add(string message, string ownerKind = null)
        {
            var count = _problemCounts.GetValueOrDefault(ownerKind ?? string.Empty);

            if (count < AchReturnImportResult.MaxProblems)
            {
                _problems.Add((ownerKind, message));
            }

            _problemCounts[ownerKind ?? string.Empty] = count + 1;
            Result.AddProblem(message);
        }

        // Problems of the file that were counted but not kept.
        public void AddUnlisted(int count)
        {
            _problemCounts[string.Empty] = _problemCounts.GetValueOrDefault(string.Empty) + count;
            Result.MoreProblems += count;
        }

        // What the import did to one kind of record, so a feature never reports the payments of another.
        public AchReturnImportResult For(string ownerKind)
        {
            var items = Result.Items.Where(item => item.OwnerKind == ownerKind).ToList();
            var problems = _problems.Where(problem => problem.OwnerKind is null || problem.OwnerKind == ownerKind)
                .Take(AchReturnImportResult.MaxProblems)
                .Select(problem => problem.Message)
                .ToList();

            return new AchReturnImportResult
            {
                Returned = items.Count(item => item.Kind != AchReturnItemKind.NoticeOfChange && item.Status == AchReturnItemStatus.Applied),
                Corrected = items.Count(item => item.Kind == AchReturnItemKind.NoticeOfChange && item.Status == AchReturnItemStatus.Applied),
                AccountsToCheck = items.Count(item => item.Status == AchReturnItemStatus.Applied && item.NeedsAccountCheck),
                Pending = items.Count(item => item.Status == AchReturnItemStatus.Pending),
                NeedsReview = items.Count(item => item.Status == AchReturnItemStatus.NeedsReview),
                Unmatched = Result.Unmatched,
                AlreadyImported = Result.AlreadyImported,
                Problems = problems,
                MoreProblems = _problemCounts.GetValueOrDefault(string.Empty) + _problemCounts.GetValueOrDefault(ownerKind) - problems.Count,
                Items = items,
            };
        }
    }
}
