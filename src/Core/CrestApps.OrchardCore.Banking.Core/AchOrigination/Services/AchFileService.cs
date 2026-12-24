using System.Globalization;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Numbering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Makes bank files with the ACH library, keeps the register of them and moves each through its life.
/// </summary>
public sealed class AchFileService : IAchFileService
{
    private const string Currency = "USD";
    private const string FileNumberSeries = "AchOrigination:File:";

    // An entry's amount has ten digits, in cents.
    private const decimal MaxEntryAmount = 99_999_999.99m;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IAchOriginatedFileStore _files;
    private readonly IAchOriginatedEntryStore _entries;
    private readonly IAchReturnItemStore _returnItems;
    private readonly IAchFileContentStore _contents;
    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly IEnumerable<IBankRoutingValidator> _routingValidators;
    private readonly INumberSequence _numbers;
    private readonly IAchFileWriter _writer;
    private readonly IAchFileReader _reader;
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
    /// Initializes a new instance of the <see cref="AchFileService"/> class.
    /// </summary>
    /// <param name="files">The register of files.</param>
    /// <param name="entries">The entries of the files.</param>
    /// <param name="returnItems">What the bank sent back, which proves that it processed a file.</param>
    /// <param name="contents">The content of the files.</param>
    /// <param name="profiles">The originator profiles.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Reads account numbers.</param>
    /// <param name="routingValidators">The checks of routing numbers.</param>
    /// <param name="numbers">The number sequences.</param>
    /// <param name="writer">Writes the Nacha format.</param>
    /// <param name="reader">Reads the Nacha format of a file made before files were recorded.</param>
    /// <param name="calendar">The banking days.</param>
    /// <param name="transports">The ways files go to the bank.</param>
    /// <param name="handlers">The features entries belong to.</param>
    /// <param name="observers">Those who hear of files.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="httpContextAccessor">The signed-in person.</param>
    /// <param name="locks">The locks.</param>
    /// <param name="session">The unit of work.</param>
    /// <param name="localClock">The site's local time.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchFileService(
        IAchOriginatedFileStore files,
        IAchOriginatedEntryStore entries,
        IAchReturnItemStore returnItems,
        IAchFileContentStore contents,
        INamedCatalog<AchOriginatorProfile> profiles,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        IEnumerable<IBankRoutingValidator> routingValidators,
        INumberSequence numbers,
        IAchFileWriter writer,
        IAchFileReader reader,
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
        ILogger<AchFileService> logger,
        IStringLocalizer<AchFileService> stringLocalizer)
    {
        _files = files;
        _entries = entries;
        _returnItems = returnItems;
        _contents = contents;
        _profiles = profiles;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _routingValidators = routingValidators;
        _numbers = numbers;
        _writer = writer;
        _reader = reader;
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
    public async Task<AchFileCreateResult> CreateAsync(AchFileCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.OwnerKind);
        ArgumentNullException.ThrowIfNull(request.Profile);

        var profile = request.Profile;
        var source = string.IsNullOrEmpty(profile.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(profile.BankAccountId, cancellationToken);
        var createdLocal = (await _localClock.GetLocalNowAsync()).DateTime;
        var today = DateOnly.FromDateTime(createdLocal);
        var settings = await _siteService.GetSettingsAsync<AchOriginationSettings>();
        var errors = CheckOriginator(profile, source);

        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        var entries = request.Batches.SelectMany(batch => batch.Entries).ToList();

        if (entries.Count == 0)
        {
            return Refused([S["There is no entry to write to the file."]]);
        }

        CheckBatches(request, settings, today, errors);

        var accounts = await CheckEntriesAsync(entries, request.SourceKind, errors, cancellationToken);
        var credits = CurrencyScale.Round(entries.Where(entry => !entry.IsDebit).Sum(entry => entry.Amount), Currency);
        var debits = CurrencyScale.Round(entries.Where(entry => entry.IsDebit).Sum(entry => entry.Amount), Currency);

        CheckLimit(credits, profile.MaxFileCredits, S["The file sends out {0}, and {1} may send {2} in one file.", Money(credits, request.SourceKind), profile.Name, Money(profile.MaxFileCredits)], errors);
        CheckLimit(debits, profile.MaxFileDebits, S["The file collects {0}, and {1} may collect {2} in one file.", Money(debits), profile.Name, Money(profile.MaxFileDebits)], errors);

        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        var originKey = OriginKeyOf(profile, source);
        long number;

        try
        {
            // The sequence stays locked until this unit of work is saved, so files between one origin and one bank are
            // made one after another: what is read below cannot change before the file is recorded.
            number = await _numbers.NextAsync(FileNumberSeries + originKey, cancellationToken: cancellationToken);
        }
        catch (TimeoutException)
        {
            return Refused([S["Another file is being made for this bank. Try again in a moment."]]);
        }

        if (!string.IsNullOrEmpty(request.GroupId) && await _files.FindByGroupAsync(request.OwnerKind, request.GroupId, cancellationToken) is { } existing)
        {
            return await RepeatAsync(existing, entries, cancellationToken);
        }

        var sent = await _entries.ListSentAsync(request.OwnerKind, entries.Select(entry => entry.OwnerId).ToList(), cancellationToken);

        if (sent.Count > 0)
        {
            return Refused([.. sent.Select(entry => S["{0} to {1} is in another bank file already. A payment is never sent twice.", Money(entry.Amount, entry.SourceKind), entry.Name].Value)]);
        }

        var filesToday = await _files.ListByDayAsync(originKey, today, cancellationToken);
        var sentToday = filesToday.Where(file => file.ProfileId == profile.ItemId && file.Status != AchFileStatus.Rejected).ToList();
        var dayCredits = sentToday.Sum(file => file.TotalCredits) + credits;
        var dayDebits = sentToday.Sum(file => file.TotalDebits) + debits;

        CheckLimit(dayCredits, profile.MaxDayCredits, S["With this file, {0} leaves today, and {1} may send {2} in a day.", Money(dayCredits, request.SourceKind), profile.Name, Money(profile.MaxDayCredits)], errors);
        CheckLimit(dayDebits, profile.MaxDayDebits, S["With this file, {0} is collected today, and {1} may collect {2} in a day.", Money(dayDebits), profile.Name, Money(profile.MaxDayDebits)], errors);

        // The bank tells the files of a day apart by one letter or digit, so it is never used twice, even after a file
        // was rejected.
        var modifierIndex = Math.Max(request.KnownFilesToday, filesToday.Select(file => AchFormat.FileIdModifiers.IndexOf(file.FileIdModifier, StringComparison.Ordinal) + 1).DefaultIfEmpty(0).Max());

        if (modifierIndex >= AchFormat.FileIdModifiers.Length)
        {
            errors.Add(S["The bank tells at most {0} files of a day apart, and they were all sent. Send this one tomorrow.", AchFormat.FileIdModifiers.Length]);
        }

        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        var numbers = await RevealAsync(request, source, accounts, errors, cancellationToken);

        if (errors.Count > 0)
        {
            return Refused(errors);
        }

        var writeRequest = Describe(request, source, accounts, numbers, createdLocal, today);

        writeRequest.FileIdModifier = AchFormat.FileIdModifier(modifierIndex);

        // A return names its entry by trace number alone, so every file of a bank takes its numbers from one series. A
        // batch with an offset takes one more number.
        var series = AchTraceNumbers.SeriesOf(writeRequest.Batches[0].OriginatingDfi);
        var traceCount = entries.Count + writeRequest.Batches.Count(batch => batch.Offset is not null && NetCents(batch) != 0);

        try
        {
            for (var index = 0; index < traceCount; index++)
            {
                writeRequest.TraceSequences.Add(await _numbers.NextAsync(series, cancellationToken: cancellationToken));
            }
        }
        catch (TimeoutException)
        {
            return Refused([S["Another file is being made for this bank. Try again in a moment."]]);
        }

        AchFileResult written;

        try
        {
            written = _writer.Write(writeRequest);
        }
        catch (ArgumentException)
        {
            // The message of the exception may carry account data, so it is neither shown nor logged.
            return Refused([S["A routing or account number doesn't fit the bank file. Check the bank accounts and the ACH originator."]]);
        }

        var contentHash = AchContentHash.Compute(written.Text);

        if (await _files.HasContentAsync(contentHash, cancellationToken))
        {
            return Refused([S["The same file was made before."]]);
        }

        var content = Encoding.ASCII.GetBytes(written.Text);
        var file = new AchOriginatedFile
        {
            ItemId = UniqueId.GenerateId(),
            ProfileId = profile.ItemId,
            ProfileName = profile.Name,
            BankAccountId = source.ItemId,
            OwnerKind = request.OwnerKind,
            GroupId = request.GroupId,
            SourceKind = request.SourceKind,
            AccessScope = request.AccessScope,
            FileName = $"ach-{createdLocal.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture)}-{writeRequest.FileIdModifier}.txt",
            Number = number,
            FileIdModifier = writeRequest.FileIdModifier.ToString(),
            CreationDate = today,
            OriginKey = originKey,
            Status = AchFileStatus.Created,
            Batches = written.File.Batches.Select(Summarize).ToList(),
            EntryCount = entries.Count,
            TotalCredits = credits,
            TotalDebits = debits,
            EntryHash = written.File.Control.EntryHash.ToString("D10", CultureInfo.InvariantCulture),
            ContentHash = contentHash,
            CreatedUtc = _clock.UtcNow,
            CreatedBy = AchOriginationActor.Of(_httpContextAccessor).Name,
        };

        await _contents.WriteAsync(file.ItemId, content);
        await _files.CreateAsync(file, cancellationToken);
        await RecordEntriesAsync(request, file, accounts, written.TraceNumbers, cancellationToken);
        await NotifyAsync(file, AchFileChangeKind.Created, null, cancellationToken);

        return new AchFileCreateResult
        {
            File = file,
            Content = content,
            TraceNumbers = written.TraceNumbers,
        };
    }

    /// <inheritdoc />
    public async Task<string> CheckArrivalDateAsync(AchOriginatorProfile profile, DateOnly arrivalDate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return CheckArrivalDate(profile, arrivalDate, DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime));
    }

    /// <inheritdoc />
    public async Task<AchOriginatedFile> FindByIdAsync(string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id) ? null : await _files.FindByIdAsync(id, cancellationToken);

    /// <inheritdoc />
    public async Task<AchOriginatedFile> FindByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(ownerKind) || string.IsNullOrEmpty(groupId) ? null : await _files.FindByGroupAsync(ownerKind, groupId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedFile>> ListWaitingAsync(string ownerKind, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(ownerKind) ? [] : await _files.ListWaitingAsync(ownerKind, cancellationToken);

    /// <inheritdoc />
    public async Task<AchFileCreateResult> RegisterAsync(AchFileRegisterRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.OwnerKind);
        ArgumentException.ThrowIfNullOrEmpty(request.GroupId);

        var text = Encoding.ASCII.GetString(request.Content ?? []);
        var read = _reader.Read(text).File;

        if (request.Entries.Count == 0 || read.Batches.Count == 0 || string.IsNullOrWhiteSpace(read.Header.ImmediateOrigin))
        {
            return Refused([S["The file is not a bank file this site can read."]]);
        }

        // What the bank sent back before the file had a record can prove that somebody uploaded it, so nothing is taken in
        // between reading that and recording the file.
        var (locker, locked) = await _locks.TryAcquireLockAsync(AchFileLockKeys.Returns, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return Refused([S["The bank's returns are being imported. Try again in a moment."]]);
        }

        await using (locker)
        {
            return await RegisterLockedAsync(request, text, read, cancellationToken);
        }
    }

    private async Task<AchFileCreateResult> RegisterLockedAsync(AchFileRegisterRequest request, string text, AchFile read, CancellationToken cancellationToken)
    {
        var originKey = string.Join(':', DigitsOf(read.Header.ImmediateDestination), read.Header.ImmediateOrigin.Trim());
        long number;

        try
        {
            // One at a time per bank, as when files are made: the first caller records it and the others find it.
            number = await _numbers.NextAsync(FileNumberSeries + originKey, cancellationToken: cancellationToken);
        }
        catch (TimeoutException)
        {
            return Refused([S["Another file is being made for this bank. Try again in a moment."]]);
        }

        if (await _files.FindByGroupAsync(request.OwnerKind, request.GroupId, cancellationToken) is { } existing)
        {
            // The number was written already. Saved now, so the caller's work after this does not keep the database locked.
            await _session.SaveChangesAsync(cancellationToken);

            return new AchFileCreateResult { File = existing, Content = request.Content, AlreadyExisted = true };
        }

        // A returned payment was recorded without its file before.
        var recorded = (await _entries.ListSentAsync(request.OwnerKind, request.Entries.Select(entry => entry.OwnerId).ToList(), cancellationToken))
            .ToDictionary(entry => entry.OwnerId, StringComparer.Ordinal);

        if (recorded.Values.FirstOrDefault(entry => !string.IsNullOrEmpty(entry.FileId)) is { } sent)
        {
            await _session.SaveChangesAsync(cancellationToken);

            return Refused([S["{0} to {1} is in another bank file already. A payment is never sent twice.", Money(sent.Amount, sent.SourceKind), sent.Name]]);
        }

        var file = new AchOriginatedFile
        {
            ItemId = UniqueId.GenerateId(),
            ProfileId = request.Profile?.ItemId,
            ProfileName = request.Profile?.Name ?? request.BankAccountName,
            BankAccountId = request.BankAccountId,
            OwnerKind = request.OwnerKind,
            GroupId = request.GroupId,
            SourceKind = request.SourceKind,
            AccessScope = request.AccessScope,
            FileName = request.FileName,
            Number = number,
            FileIdModifier = read.Header.FileIdModifier.ToString(),
            CreationDate = read.Header.CreationDate,
            OriginKey = originKey,
            Status = AchFileStatus.Created,
            Batches = read.Batches.Select(Summarize).ToList(),
            EntryCount = request.Entries.Count,
            TotalCredits = CurrencyScale.Round(request.Entries.Where(entry => !entry.IsDebit).Sum(entry => entry.Amount), Currency),
            TotalDebits = CurrencyScale.Round(request.Entries.Where(entry => entry.IsDebit).Sum(entry => entry.Amount), Currency),
            EntryHash = read.Control.EntryHash.ToString("D10", CultureInfo.InvariantCulture),
            ContentHash = AchContentHash.Compute(text),
            CreatedUtc = request.CreatedUtc,
            CreatedBy = request.CreatedBy,
        };
        var answers = await FindAnswersAsync(request, read, cancellationToken);
        var isAnswered = (answers.Count > 0 || request.Entries.Any(entry => !string.IsNullOrEmpty(entry.ReturnCode))) && AchFileAnswer.Record(file, _clock.UtcNow);

        await _contents.WriteAsync(file.ItemId, request.Content);
        await _files.CreateAsync(file, cancellationToken);

        foreach (var entry in request.Entries)
        {
            await RegisterEntryAsync(file, recorded.GetValueOrDefault(entry.OwnerId) ?? entry, read.Batches, cancellationToken);
        }

        foreach (var answer in answers)
        {
            answer.FileId = file.ItemId;
            await _returnItems.UpdateAsync(answer, cancellationToken);
        }

        await NotifyAsync(file, AchFileChangeKind.Created, null, cancellationToken);

        if (isAnswered)
        {
            await NotifyAsync(file, AchFileChangeKind.Transmitted, null, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        return new AchFileCreateResult { File = file, Content = request.Content };
    }

    /// <inheritdoc />
    public async Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken = default)
    {
        byte[] content = null;

        await ChangeAsync(id, async (file, token) =>
        {
            // The payments of a rejected file may be in another one: sending both pays twice.
            if (file.Status == AchFileStatus.Rejected || await _contents.ReadAsync(file.ItemId, token) is not { } read)
            {
                return new AchFileActionResult(false, file);
            }

            // Somebody who downloads a file that was not given out before is about to upload it. A copy of one that is out is
            // only read.
            if (file.Status == AchFileStatus.Created && file.DownloadedUtc is null && await AskOwnerAsync(file, token) is not null)
            {
                return new AchFileActionResult(false, file);
            }

            file.DownloadedUtc = _clock.UtcNow;
            file.DownloadedBy = AchOriginationActor.Of(_httpContextAccessor).Name;

            // Saved before the file is given out, so nothing sends it after somebody has it.
            var saved = await SaveAsync(file, file.Status, AchFileChangeKind.Downloaded, null, token);

            content = read;

            return saved;
        }, cancellationToken);

        return content;
    }

    /// <inheritdoc />
    public Task<AchFileActionResult> ConfirmNotUploadedAsync(string id, CancellationToken cancellationToken = default)
        => ChangeAsync(id, async (file, token) =>
        {
            if (file.Status != AchFileStatus.Created || file.DownloadedUtc is null)
            {
                return new AchFileActionResult(false, file, S["Only a file that was downloaded and waits to be sent can be recorded as not uploaded."]);
            }

            if (await IsProcessedAsync(file, token))
            {
                return new AchFileActionResult(false, file, AlreadyProcessed());
            }

            file.DownloadedUtc = null;
            file.DownloadedBy = null;

            return await SaveAsync(file, AchFileStatus.Created, AchFileChangeKind.NotUploaded, null, token);
        }, cancellationToken);

    /// <inheritdoc />
    public async Task<string> CheckSendAsync(AchOriginatedFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Status != AchFileStatus.Created)
        {
            return await AlreadySentAsync(file);
        }

        if (await IsProcessedAsync(file, cancellationToken))
        {
            return AlreadyProcessed();
        }

        if (file.DownloadedUtc is { } downloaded)
        {
            return string.IsNullOrEmpty(file.DownloadedBy)
                ? S["The file was downloaded {0} and may be at the bank. Mark it sent, or record that it was not uploaded.", await LocalTimeAsync(downloaded)]
                : S["{0} downloaded the file {1}, and it may be at the bank. Mark it sent, or record that it was not uploaded.", file.DownloadedBy, await LocalTimeAsync(downloaded)];
        }

        if (await FindWaitingLineAsync(file, cancellationToken) is { } line)
        {
            // A notice of change someone closed without its payment can't be settled as it is.
            return line is { Kind: AchReturnItemKind.NoticeOfChange, Status: AchReturnItemStatus.Reviewed }
                ? S["The bank sent back {0} for the trace number {1}, which a payment of this file has. If the bank has the file, mark it sent. If it does not, someone who may see the payment has to import the bank's file again, then record the line as reviewed under ACH returns.", line.Code, line.TraceNumber]
                : S["The bank sent back {0} for the trace number {1}, which a payment of this file has. If the bank has the file, mark it sent. If it does not, settle the line under ACH returns first.", line.Code, line.TraceNumber];
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return file.Batches.Any(batch => batch.EffectiveDate < today)
            ? S["The day the money of the file arrives has passed. Mark the file not sent, then make its payments again with a later day."]
            : await AskOwnerAsync(file, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> MayBeAtBankAsync(AchOriginatedFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        return file.Status switch
        {
            AchFileStatus.Rejected => false,
            AchFileStatus.Created => file.DownloadedUtc is not null
                || await FindWaitingLineAsync(file, cancellationToken) is not null
                || await IsProcessedAsync(file, cancellationToken),
            _ => true,
        };
    }

    /// <inheritdoc />
    public Task<AchFileActionResult> TransmitAsync(string id, CancellationToken cancellationToken = default)
        => ChangeAsync(id, SendAsync, cancellationToken);

    /// <inheritdoc />
    public Task<AchFileActionResult> ClaimAsync(string id, string claimedBy, CancellationToken cancellationToken = default)
        => ChangeAsync(id, async (file, token) =>
        {
            if (await CheckSendAsync(file, token) is { } refusal)
            {
                return new AchFileActionResult(false, file, refusal);
            }

            await StartSendingAsync(file, claimedBy, token);

            return new AchFileActionResult(true, file);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<AchFileActionResult> CompleteClaimAsync(string id, string claimToken, CancellationToken cancellationToken = default)
        => ChangeAsync(id, (file, token) => FinishSendingAsync(file, claimToken, null, token), cancellationToken);

    /// <inheritdoc />
    public Task<AchFileActionResult> ReopenAsync(string id, CancellationToken cancellationToken = default)
        => ChangeAsync(id, async (file, token) =>
        {
            if (file.Status != AchFileStatus.Transmitting)
            {
                return new AchFileActionResult(false, file, S["Only a file that was being sent can be sent again."]);
            }

            if (await StillSendingAsync(file) is { } busy)
            {
                return new AchFileActionResult(false, file, busy);
            }

            if (await IsProcessedAsync(file, token))
            {
                return new AchFileActionResult(false, file, AlreadyProcessed());
            }

            StopSending(file);

            return await SaveAsync(file, AchFileStatus.Created, AchFileChangeKind.Reopened, null, token);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<AchFileActionResult> MarkTransmittedAsync(string id, string sentBy = null, CancellationToken cancellationToken = default)
        => ChangeAsync(id, (file, token) => SaveTransmittedAsync(file, sentBy, null, token), cancellationToken);

    /// <inheritdoc />
    public Task<AchFileActionResult> AcknowledgeAsync(string id, CancellationToken cancellationToken = default)
        => ChangeAsync(id, async (file, token) =>
        {
            if (!AchFileStatuses.Transitions.CanMove(file.Status, AchFileStatus.Acknowledged))
            {
                return new AchFileActionResult(false, file, S["Only a file that was sent to the bank can be acknowledged."]);
            }

            file.AcknowledgedUtc = _clock.UtcNow;

            return await SaveAsync(file, AchFileStatus.Acknowledged, AchFileChangeKind.Acknowledged, null, token);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<AchFileActionResult> RejectAsync(string id, string reason, bool notProcessed = false, CancellationToken cancellationToken = default)
        => ChangeAsync(id, async (file, token) =>
        {
            if (!AchFileStatuses.Transitions.CanMove(file.Status, AchFileStatus.Rejected))
            {
                return new AchFileActionResult(false, file, S["The file was rejected already."]);
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                return new AchFileActionResult(false, file, S["Enter why the file was rejected or not sent."]);
            }

            if (await StillSendingAsync(file) is { } busy)
            {
                return new AchFileActionResult(false, file, busy);
            }

            if ((file.Status != AchFileStatus.Created || file.DownloadedUtc is not null) && !notProcessed)
            {
                return new AchFileActionResult(false, file, S["Ask the bank first, then confirm that it did not process the file."]);
            }

            var handlers = _handlers.Where(handler => handler.OwnerKind == file.OwnerKind).ToList();

            if (handlers.Count == 0)
            {
                return new AchFileActionResult(false, file, S["The feature the payments of the file belong to is off. Turn it on first, so its payments are closed too."]);
            }

            var entries = await _entries.ListByFileAsync(file.ItemId, token);

            if (await IsProcessedAsync(file, token, entries))
            {
                return new AchFileActionResult(false, file, AlreadyProcessed());
            }

            file.ClaimToken = null;
            file.RejectedUtc = _clock.UtcNow;
            file.RejectionReason = reason.Trim();

            foreach (var entry in entries)
            {
                entry.IsRejected = true;
                await _entries.UpdateAsync(entry, token);
            }

            // Its records are closed in the same unit of work, so none is left waiting for money that never moved.
            foreach (var handler in handlers)
            {
                await handler.RejectAsync(file, entries, token);
            }

            return await SaveAsync(file, AchFileStatus.Rejected, AchFileChangeKind.Rejected, null, token);
        }, cancellationToken);

    // The feature the payments belong to may know that one of them must not be made any more. While it is off nobody knows, so
    // the file stays here.
    private async Task<string> AskOwnerAsync(AchOriginatedFile file, CancellationToken cancellationToken)
    {
        var handlers = _handlers.Where(handler => handler.OwnerKind == file.OwnerKind).ToList();

        if (handlers.Count == 0)
        {
            return S["Nobody can check whether the payments of the file may still be made, because the feature they belong to is off: {0}. Turn it on first.", FeatureOf(file.OwnerKind)];
        }

        foreach (var handler in handlers)
        {
            if (await handler.CheckSendAsync(file, cancellationToken) is { } refusal)
            {
                return refusal;
            }
        }

        return null;
    }

    private static string FeatureOf(string ownerKind)
        => ownerKind switch
        {
            BankDebitsConstants.AchOwnerKind => "Bank Debits",
            DisbursementsConstants.AchOwnerKind => "Direct Deposit",
            _ => ownerKind,
        };

    // One change at a time per file, from a fresh read to the commit, so two people never both send it.
    private async Task<AchFileActionResult> ChangeAsync(string id, Func<AchOriginatedFile, CancellationToken, Task<AchFileActionResult>> change, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(id))
        {
            return new AchFileActionResult(false, null, S["The file no longer exists."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(AchFileLockKeys.File(id), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new AchFileActionResult(false, await FindByIdAsync(id, cancellationToken), S["Someone else is changing the file. Try again in a moment."]);
        }

        await using (locker)
        {
            if (await _files.ReloadAsync(id, cancellationToken) is not { } file)
            {
                return new AchFileActionResult(false, null, S["The file no longer exists."]);
            }

            return await change(file, cancellationToken);
        }
    }

    private async Task<AchFileActionResult> SendAsync(AchOriginatedFile file, CancellationToken cancellationToken)
    {
        if (await CheckSendAsync(file, cancellationToken) is { } refusal)
        {
            return new AchFileActionResult(false, file, refusal);
        }

        var profile = await FindProfileAsync(file, cancellationToken);
        var name = string.IsNullOrEmpty(profile?.TransportName) ? ManualAchFileTransport.TransportName : profile.TransportName;

        if (_transports.FirstOrDefault(entry => string.Equals(entry.Name, name, StringComparison.Ordinal)) is not { } transport)
        {
            return new AchFileActionResult(false, file, S["The feature that sends this file is off."]);
        }

        if (await _contents.ReadAsync(file.ItemId, cancellationToken) is not { } content)
        {
            return new AchFileActionResult(false, file, S["The file can't be read on this site."]);
        }

        var source = string.IsNullOrEmpty(profile?.BankAccountId) ? null : await _bankAccounts.FindByIdAsync(profile.BankAccountId, cancellationToken);

        // Saved before the bank is called: if something fails after it may have sent, the file is never sent again by
        // itself.
        await StartSendingAsync(file, transport.DisplayName, cancellationToken);

        var claimToken = file.ClaimToken;
        AchTransmissionResult result;

        try
        {
            result = await transport.SendAsync(AchTransportOriginators.Of(profile, source), new AchOutgoingFile { Key = file.ItemId, FileName = file.FileName, Content = content }, cancellationToken);
        }
        catch (Exception exception)
        {
            // Also a request that timed out, which throws the same exception as a cancelled one.
            _logger.LogError(exception, "Sending the ACH file {FileId} failed. Whether the bank received it is not known.", file.ItemId);

            // Nothing sends it any more, so a person who asked the bank may settle it at once.
            var failed = await _files.ReloadAsync(file.ItemId, CancellationToken.None);

            if (failed is not null && string.Equals(failed.ClaimToken, claimToken, StringComparison.Ordinal))
            {
                failed.ClaimToken = null;
                await _files.UpdateAsync(failed, CancellationToken.None);
                await _session.SaveChangesAsync(CancellationToken.None);
            }

            if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new AchFileActionResult(false, failed, S["Something failed while the file was being sent. Check with the bank whether it arrived."]);
        }

        // The commit above made the session forget the file. The bank has answered, so what it said is saved even when the
        // person left the page meanwhile.
        file = await _files.ReloadAsync(file.ItemId, CancellationToken.None);

        if (file is null)
        {
            return new AchFileActionResult(false, null, S["The file no longer exists."]);
        }

        if (result.Status == AchTransmissionStatus.Transmitted)
        {
            var finished = await FinishSendingAsync(file, claimToken, result.Reference, CancellationToken.None);

            if (!finished.Succeeded)
            {
                _logger.LogError("The ACH file {FileId} went to the bank, but its record changed while it was being sent and says {Status}.", file.ItemId, file.Status);
            }

            return finished;
        }

        // Neither a refusal nor a transport that waits for a person sent anything.
        if (file.Status == AchFileStatus.Transmitting && string.Equals(file.ClaimToken, claimToken, StringComparison.Ordinal))
        {
            file.Status = AchFileStatus.Created;
            StopSending(file);
            await _files.UpdateAsync(file, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        return new AchFileActionResult(false, file, result.Status == AchTransmissionStatus.AwaitingManualUpload
            ? S["Download the file, upload it on your bank's site, then mark it sent."]
            : S["The file could not be sent. {0}", string.Join(" ", result.Errors)]);
    }

    private async Task StartSendingAsync(AchOriginatedFile file, string sentBy, CancellationToken cancellationToken)
    {
        file.Status = AchFileStatus.Transmitting;
        file.TransmissionStartedUtc = _clock.UtcNow;
        file.TransmittedBy = sentBy;
        file.ClaimToken = UniqueId.GenerateId();
        await _files.UpdateAsync(file, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    private static void StopSending(AchOriginatedFile file)
    {
        file.TransmissionStartedUtc = null;
        file.TransmittedBy = null;
        file.ClaimToken = null;
    }

    // The sender says that the bank has the file. It is believed only while it still holds the file: otherwise someone let
    // the file be sent again, rejected it or marked it sent meanwhile, and a person must look.
    private async Task<AchFileActionResult> FinishSendingAsync(AchOriginatedFile file, string claimToken, string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(claimToken) || !string.Equals(file.ClaimToken, claimToken, StringComparison.Ordinal))
        {
            return new AchFileActionResult(false, file, file.Status switch
            {
                AchFileStatus.Rejected => S["The file was recorded as rejected or not sent while it was being sent."],
                AchFileStatus.Created => S["The file was let go out again while it was being sent."],
                AchFileStatus.Transmitting => S["The file is being sent again by something else."],
                _ => S["Someone else recorded the file as sent while it was being sent. Check that the bank has it only once."],
            });
        }

        // The bank sent back something about the file before its sender was done, which recorded it as sent.
        if (file.Status is AchFileStatus.Transmitted or AchFileStatus.Acknowledged)
        {
            file.ClaimToken = null;
            file.TransportReference ??= reference;
            await _files.UpdateAsync(file, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            return new AchFileActionResult(true, file);
        }

        return await SaveTransmittedAsync(file, file.TransmittedBy, reference, cancellationToken);
    }

    private async Task<AchFileActionResult> SaveTransmittedAsync(AchOriginatedFile file, string sentBy, string reference, CancellationToken cancellationToken)
    {
        if (!AchFileStatuses.Transitions.CanMove(file.Status, AchFileStatus.Transmitted))
        {
            return new AchFileActionResult(false, file, await AlreadySentAsync(file));
        }

        file.ClaimToken = null;
        file.TransmittedUtc = _clock.UtcNow;
        file.TransmittedBy = sentBy ?? AchOriginationActor.Of(_httpContextAccessor).Name;
        file.TransportReference = reference;

        return await SaveAsync(file, AchFileStatus.Transmitted, AchFileChangeKind.Transmitted, sentBy, cancellationToken);
    }

    private async Task<AchFileActionResult> SaveAsync(AchOriginatedFile file, AchFileStatus status, AchFileChangeKind kind, string actor, CancellationToken cancellationToken)
    {
        file.Status = status;
        await _files.UpdateAsync(file, cancellationToken);
        await NotifyAsync(file, kind, actor, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return new AchFileActionResult(true, file);
    }

    private async Task<string> AlreadySentAsync(AchOriginatedFile file)
        => file.Status switch
        {
            AchFileStatus.Rejected => S["The file was rejected and can't be sent."],
            AchFileStatus.Transmitting => await StillSendingAsync(file) ?? S["The file was being sent when something failed. Check with the bank whether it arrived, then mark it sent or let it be sent again."],
            _ => S["The file was already sent."],
        };

    // Why nobody can say yet that the file did not reach the bank, or null.
    private async Task<string> StillSendingAsync(AchOriginatedFile file)
        => AchFileStatuses.SendingUntilUtc(file) is { } until && until > _clock.UtcNow
            ? S["The file is being sent now. If it is still not recorded as sent at {0}, ask the bank whether it arrived.", await LocalTimeAsync(until)]
            : null;

    private string AlreadyProcessed()
        => S["The bank sent back returns or notices of change for this file, so it processed the file. Its other payments were made."];

    // Kept on the file when the bank's answer is imported. Answers recorded for its entries count too: one that fits more
    // than one payment names no file.
    private async Task<bool> IsProcessedAsync(AchOriginatedFile file, CancellationToken cancellationToken, IReadOnlyList<AchOriginatedEntry> entries = null)
        => file.ProcessedUtc is not null
            || (entries ?? await _entries.ListByFileAsync(file.ItemId, cancellationToken)).Any(entry => !string.IsNullOrEmpty(entry.ReturnCode))
            || await _returnItems.HasForFileAsync(file.ItemId, cancellationToken);

    // What the bank sent back that can be about a payment of a file nobody recorded as sent. The file may be at the bank all
    // the same, so the site doesn't send it by itself until a person says what the line is about.
    private async Task<AchReturnItem> FindWaitingLineAsync(AchOriginatedFile file, CancellationToken cancellationToken)
    {
        var entries = (await _entries.ListByFileAsync(file.ItemId, cancellationToken)).ToLookup(entry => entry.TraceNumber, StringComparer.Ordinal);

        return (await _returnItems.ListByTraceNumbersAsync([.. entries.Select(trace => trace.Key)], cancellationToken))
            .FirstOrDefault(item => entries[item.TraceNumber].Any(entry => AchReturnHolds.KeepsFromSending(item, entry)));
    }

    private async Task<string> LocalTimeAsync(DateTime utc)
        => (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).ToString("g", CultureInfo.CurrentCulture);

    private async Task<AchOriginatorProfile> FindProfileAsync(AchOriginatedFile file, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(file.ProfileId) ? null : await _profiles.FindByIdAsync(file.ProfileId, cancellationToken);

    private async Task NotifyAsync(AchOriginatedFile file, AchFileChangeKind kind, string actor, CancellationToken cancellationToken)
    {
        var (name, id) = AchOriginationActor.Of(_httpContextAccessor);
        var change = new AchFileChange
        {
            File = file,
            Kind = kind,
            Actor = actor ?? name,
            ActorId = id,
        };

        foreach (var observer in _observers)
        {
            await observer.OnFileChangedAsync(change, cancellationToken);
        }
    }

    private static AchFileCreateResult Refused(IReadOnlyList<string> errors)
        => new() { Errors = errors };

    private static string Money(decimal? amount, string sourceKind = null)
        => AccountCheckAmounts.AreHidden(sourceKind) ? AccountCheckAmounts.Mask : CurrencyScale.Format(amount ?? 0, Currency);

    private static void CheckLimit(decimal amount, decimal? limit, string message, List<string> errors)
    {
        if (limit is { } most && amount > most)
        {
            errors.Add(message);
        }
    }

    private static string OriginKeyOf(AchOriginatorProfile profile, BankAccount source)
        => string.Join(':', DigitsOf(string.IsNullOrWhiteSpace(profile.ImmediateDestination) ? source.RoutingNumber : profile.ImmediateDestination), profile.ImmediateOrigin.Trim());

    private static string DigitsOf(string value)
        => new((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    private List<string> CheckOriginator(AchOriginatorProfile profile, BankAccount source)
    {
        if (source is null)
        {
            return [S["The bank account of the ACH originator {0} no longer exists.", profile.Name]];
        }

        if (!profile.IsEnabled)
        {
            return [S["The ACH originator {0} is off.", profile.Name]];
        }

        if (!BankAccountKinds.IsDeposit(source.Kind) || !BankAccountNumbers.HasNumbers(source))
        {
            return [S["A bank file moves money only from or to a checking or savings account with its numbers, and {0} is not one.", source.Name]];
        }

        if (source.Status is BankAccountStatus.Closed or BankAccountStatus.Failed)
        {
            return [S["The bank account {0} is closed or failed.", source.Name]];
        }

        if (string.IsNullOrWhiteSpace(profile.ImmediateOrigin) || string.IsNullOrWhiteSpace(profile.CompanyIdentification) || string.IsNullOrWhiteSpace(profile.CompanyName))
        {
            return [S["Enter the immediate origin, the company name and the company identification of the ACH originator {0} first.", profile.Name]];
        }

        var errors = new List<string>();

        foreach (var routing in new[] { source.RoutingNumber, profile.ImmediateDestination, profile.OriginatingRoutingNumber })
        {
            if (!string.IsNullOrWhiteSpace(routing) && !AchRoutingNumbers.IsValid(_routingValidators, routing))
            {
                errors.Add(S["{0} is not a valid routing number. Check the ACH originator {1} and its bank account.", routing, profile.Name]);
            }
        }

        return errors;
    }

    private void CheckBatches(AchFileCreateRequest request, AchOriginationSettings settings, DateOnly today, List<string> errors)
    {
        foreach (var batch in request.Batches)
        {
            if (!AchSecCodes.IsSupported(batch.SecCode))
            {
                errors.Add(S["The standard entry class {0} is not one this site sends.", batch.SecCode]);
            }

            if (string.IsNullOrWhiteSpace(batch.EntryDescription) && string.IsNullOrWhiteSpace(request.Profile.CompanyEntryDescription))
            {
                errors.Add(S["Enter the company entry description of the ACH originator {0}, such as PAYROLL.", request.Profile.Name]);
            }

            if (CheckArrivalDate(request.Profile, batch.EffectiveDate, today) is { } problem)
            {
                errors.Add(problem);
            }
            else if (batch.EffectiveDate == today)
            {
                foreach (var entry in batch.Entries.Where(entry => entry.Amount > settings.SameDayEntryLimit))
                {
                    errors.Add(S["{0} to {1} is over the same-day limit of {2}.", Money(entry.Amount), entry.Name, Money(settings.SameDayEntryLimit)]);
                }
            }
        }
    }

    private string CheckArrivalDate(AchOriginatorProfile profile, DateOnly date, DateOnly today)
    {
        if (date < today)
        {
            return S["The day the money arrives, {0}, is in the past.", date.ToString("d", CultureInfo.CurrentCulture)];
        }

        if (!_calendar.IsBusinessDay(date))
        {
            return S["Banks are closed on {0}. The next banking day is {1}.", date.ToString("d", CultureInfo.CurrentCulture), _calendar.NextBusinessDay(date).ToString("d", CultureInfo.CurrentCulture)];
        }

        return date == today && !profile.AllowSameDay
            ? S["The ACH originator {0} does not send same-day entries. Choose a later day.", profile.Name]
            : null;
    }

    // The small deposits that check an account go to one that isn't verified yet. They never collect money, and never carry
    // a dollar or more.
    private static bool ChecksAccount(AchFileCreateEntry entry, string sourceKind)
        => !entry.IsDebit && entry.Amount < DisbursementsConstants.AccountCheckAmountLimit && AccountCheckAmounts.AreHidden(sourceKind);

    private async Task<Dictionary<string, BankAccount>> CheckEntriesAsync(List<AchFileCreateEntry> entries, string sourceKind, List<string> errors, CancellationToken cancellationToken)
    {
        var accounts = new Dictionary<string, BankAccount>(StringComparer.Ordinal);

        if (entries.Any(entry => string.IsNullOrEmpty(entry.OwnerId)) || entries.Select(entry => entry.OwnerId).Distinct(StringComparer.Ordinal).Count() != entries.Count)
        {
            errors.Add(S["Each entry of a file belongs to a payment of its own."]);
        }

        foreach (var entry in entries)
        {
            BankAccount account = null;

            if (!string.IsNullOrEmpty(entry.BankAccountId) && !accounts.TryGetValue(entry.BankAccountId, out account))
            {
                account = await _bankAccounts.FindByIdAsync(entry.BankAccountId, cancellationToken);

                if (account is not null)
                {
                    accounts[account.ItemId] = account;
                }
            }

            if (account is null || !BankAccountNumbers.HasNumbers(account))
            {
                errors.Add(S["The bank account of {0} no longer exists or has no numbers.", entry.Name]);
            }
            else if (!BankAccountKinds.IsDeposit(account.Kind))
            {
                errors.Add(S["The bank account of {0} is not a checking or savings account, the only kinds a bank file reaches.", entry.Name]);
            }
            else if (!AchRoutingNumbers.IsValid(_routingValidators, account.RoutingNumber))
            {
                errors.Add(S["The routing number of {0} is not valid for a bank in the United States.", entry.Name]);
            }
            else if (entry.IsPrenote || ChecksAccount(entry, sourceKind)
                ? account.Status == BankAccountStatus.Closed
                : entry.IsDebit ? account.Status != BankAccountStatus.Verified : !account.CanReceivePayments())
            {
                errors.Add(entry.IsPrenote || ChecksAccount(entry, sourceKind) ? S["The bank account of {0} is closed.", entry.Name] : S["The bank account of {0} is no longer verified.", entry.Name]);
            }

            if (entry.IsPrenote ? entry.Amount != 0 : entry.Amount <= 0)
            {
                errors.Add(entry.IsPrenote ? S["The test entry of {0} carries an amount.", entry.Name] : S["The amount of {0} must be more than zero.", entry.Name]);
            }
            else if (entry.Amount > MaxEntryAmount || entry.Amount != CurrencyScale.Round(entry.Amount, Currency))
            {
                errors.Add(S["The amount of {0} must be in whole cents and at most {1}.", entry.Name, Money(MaxEntryAmount)]);
            }
        }

        return accounts;
    }

    private async Task<Dictionary<string, string>> RevealAsync(AchFileCreateRequest request, BankAccount source, Dictionary<string, BankAccount> accounts, List<string> errors, CancellationToken cancellationToken)
    {
        var numbers = new Dictionary<string, string>(StringComparer.Ordinal);
        var reason = string.IsNullOrWhiteSpace(request.RevealReason) ? S["Written to a bank file"].Value : request.RevealReason;

        async Task ReadAsync(BankAccount account, string name)
        {
            if (numbers.ContainsKey(account.ItemId))
            {
                return;
            }

            var number = await _bankAccountService.RevealAccountNumberAsync(account, reason, cancellationToken);

            if (string.IsNullOrEmpty(number))
            {
                errors.Add(S["The account number of {0} can't be read on this site.", name]);

                return;
            }

            var cleaned = AchFormat.CleanAccountNumber(number);

            if (cleaned.Length is 0 or > AchFormat.MaxAccountNumberLength)
            {
                errors.Add(S["The account number of {0} is longer than {1} characters, which a bank file can't hold. Pay it another way.", name, AchFormat.MaxAccountNumberLength]);

                return;
            }

            numbers[account.ItemId] = number;
        }

        if (request.Profile.IncludeOffset)
        {
            await ReadAsync(source, source.Name);
        }

        foreach (var entry in request.Batches.SelectMany(batch => batch.Entries))
        {
            await ReadAsync(accounts[entry.BankAccountId], entry.Name);
        }

        return numbers;
    }

    private static AchFileRequest Describe(AchFileCreateRequest request, BankAccount source, Dictionary<string, BankAccount> accounts, Dictionary<string, string> numbers, DateTime createdLocal, DateOnly today)
    {
        var profile = request.Profile;
        var originatingDfi = AchTraceNumbers.OriginatingDfiOf(string.IsNullOrWhiteSpace(profile.OriginatingRoutingNumber) ? source.RoutingNumber : profile.OriginatingRoutingNumber);
        var file = new AchFileRequest
        {
            ImmediateDestination = string.IsNullOrWhiteSpace(profile.ImmediateDestination) ? source.RoutingNumber : profile.ImmediateDestination,
            ImmediateDestinationName = profile.ImmediateDestinationName,
            ImmediateOrigin = profile.ImmediateOrigin,
            ImmediateOriginName = profile.ImmediateOriginName,
            CreatedLocal = createdLocal,
        };

        foreach (var batch in request.Batches.Where(batch => batch.Entries.Count > 0))
        {
            var written = new AchBatchRequest
            {
                SecCode = batch.SecCode,
                CompanyName = profile.CompanyName,
                CompanyDiscretionaryData = profile.CompanyDiscretionaryData,
                CompanyIdentification = profile.CompanyIdentification,
                CompanyEntryDescription = string.IsNullOrWhiteSpace(batch.EntryDescription) ? profile.CompanyEntryDescription : batch.EntryDescription,
                EffectiveDate = batch.EffectiveDate,
                IsSameDay = batch.EffectiveDate == today,
                OriginatingDfi = originatingDfi,
                Offset = profile.IncludeOffset
                    ? new AchOffsetRequest
                    {
                        RoutingNumber = source.RoutingNumber,
                        AccountNumber = numbers[source.ItemId],
                        AccountType = AchBankAccountKinds.ToAchAccountType(source.Kind),
                        Name = profile.CompanyName,
                    }
                    : null,
            };

            foreach (var entry in batch.Entries)
            {
                var account = accounts[entry.BankAccountId];

                written.Entries.Add(new AchEntryRequest
                {
                    Key = entry.OwnerId,
                    IsDebit = entry.IsDebit,
                    IsPrenote = entry.IsPrenote,
                    AccountType = AchBankAccountKinds.ToAchAccountType(account.Kind),
                    RoutingNumber = account.RoutingNumber,
                    AccountNumber = numbers[account.ItemId],
                    AmountCents = CurrencyScale.ToMinorUnits(entry.Amount, Currency),
                    IndividualId = entry.IndividualId,
                    Name = entry.Name,
                    DiscretionaryData = entry.DiscretionaryData,
                    PaymentRelatedInformation = entry.PaymentRelatedInformation,
                });
            }

            file.Batches.Add(written);
        }

        return file;
    }

    // What the offset entry carries: none is written when a batch sends out as much as it collects.
    private static long NetCents(AchBatchRequest batch)
        => batch.Entries.Where(entry => !entry.IsPrenote).Sum(entry => entry.IsDebit ? -entry.AmountCents : entry.AmountCents);

    private static AchOriginatedBatch Summarize(AchBatch batch)
        => new()
        {
            Number = batch.Header.BatchNumber,
            SecCode = batch.Header.SecCode,
            EntryDescription = batch.Header.CompanyEntryDescription,
            EffectiveDate = batch.Header.EffectiveDate ?? default,
            EntryCount = batch.Entries.Count,
            TotalCredits = batch.Control.TotalCreditCents / 100m,
            TotalDebits = batch.Control.TotalDebitCents / 100m,
        };

    private async Task RecordEntriesAsync(AchFileCreateRequest request, AchOriginatedFile file, Dictionary<string, BankAccount> accounts, Dictionary<string, string> traceNumbers, CancellationToken cancellationToken)
    {
        foreach (var batch in request.Batches)
        {
            foreach (var entry in batch.Entries)
            {
                var account = accounts[entry.BankAccountId];

                await _entries.CreateAsync(new AchOriginatedEntry
                {
                    ItemId = UniqueId.GenerateId(),
                    FileId = file.ItemId,
                    ProfileId = file.ProfileId,
                    OwnerKind = file.OwnerKind,
                    OwnerId = entry.OwnerId,
                    SourceKind = file.SourceKind,
                    AccessScope = file.AccessScope,
                    TraceNumber = traceNumbers[entry.OwnerId],
                    SecCode = batch.SecCode,
                    IsDebit = entry.IsDebit,
                    IsPrenote = entry.IsPrenote,
                    Amount = entry.Amount,
                    Name = entry.Name,
                    BankAccountId = account.ItemId,
                    RoutingNumber = account.RoutingNumber,
                    AccountNumberLastFour = BankAccountNumbers.LastDigits(account),
                    EffectiveDate = batch.EffectiveDate,
                    CreatedUtc = file.CreatedUtc,
                }, cancellationToken);
            }
        }
    }

    // The returns and notices of change about the payments of a file that had no record. The bank and the account number
    // are checked again: the file says what the payments' own records did not.
    private async Task<List<AchReturnItem>> FindAnswersAsync(AchFileRegisterRequest request, AchFile read, CancellationToken cancellationToken)
    {
        var owners = request.Entries.ToDictionary(entry => entry.OwnerId, StringComparer.Ordinal);
        var written = read.Batches.SelectMany(batch => batch.Entries).ToLookup(entry => entry.TraceNumber, StringComparer.Ordinal);
        var answers = new List<AchReturnItem>();

        foreach (var item in await _returnItems.ListByTraceNumbersAsync([.. owners.Values.Select(entry => entry.TraceNumber)], cancellationToken))
        {
            if (item.IsAnswer
                && item.OwnerKind == request.OwnerKind
                && !string.IsNullOrEmpty(item.OwnerId)
                && owners.TryGetValue(item.OwnerId, out var owner)
                && owner.TraceNumber == item.TraceNumber
                && written[item.TraceNumber].Any(entry => AchReturnService.IsSameBank(item.LineBank, entry.RoutingNumber)
                    && (string.IsNullOrEmpty(item.LineAccountLastFour) || (entry.AccountNumber ?? string.Empty).Trim().EndsWith(item.LineAccountLastFour, StringComparison.Ordinal))))
            {
                answers.Add(item);
            }
        }

        return answers;
    }

    private async Task RegisterEntryAsync(AchOriginatedFile file, AchOriginatedEntry entry, IList<AchBatch> batches, CancellationToken cancellationToken)
    {
        var isNew = string.IsNullOrEmpty(entry.ItemId);

        foreach (var batch in batches)
        {
            if (batch.Entries.FirstOrDefault(detail => string.Equals(detail.TraceNumber, entry.TraceNumber, StringComparison.Ordinal)) is { } written)
            {
                entry.SecCode = batch.Header.SecCode;
                entry.RoutingNumber = written.RoutingNumber;
                entry.EffectiveDate = batch.Header.EffectiveDate ?? entry.EffectiveDate;
            }
        }

        entry.FileId = file.ItemId;
        entry.ProfileId = file.ProfileId;
        entry.OwnerKind = file.OwnerKind;
        entry.SourceKind = file.SourceKind;
        entry.AccessScope = file.AccessScope;

        if (isNew)
        {
            entry.ItemId = UniqueId.GenerateId();
            await _entries.CreateAsync(entry, cancellationToken);
        }
        else
        {
            await _entries.UpdateAsync(entry, cancellationToken);
        }
    }

    // The same record again: its file when it asks for the same payments, a refusal otherwise.
    private async Task<AchFileCreateResult> RepeatAsync(AchOriginatedFile file, List<AchFileCreateEntry> requested, CancellationToken cancellationToken)
    {
        var recorded = (await _entries.ListByFileAsync(file.ItemId, cancellationToken)).ToDictionary(entry => entry.OwnerId, StringComparer.Ordinal);
        var same = recorded.Count == requested.Count && requested.All(entry => recorded.TryGetValue(entry.OwnerId, out var known)
            && known.Amount == entry.Amount
            && known.IsDebit == entry.IsDebit
            && known.IsPrenote == entry.IsPrenote
            && known.BankAccountId == entry.BankAccountId);

        if (!same)
        {
            return Refused([S["The file {0} was made for this already, with other entries. Mark it not sent before you make another.", file.FileName]]);
        }

        if (await _contents.ReadAsync(file.ItemId, cancellationToken) is not { } content)
        {
            return Refused([S["The file {0} was made for this already and can't be read on this site.", file.FileName]]);
        }

        return new AchFileCreateResult
        {
            File = file,
            Content = content,
            TraceNumbers = recorded.ToDictionary(entry => entry.Key, entry => entry.Value.TraceNumber, StringComparer.Ordinal),
            AlreadyExisted = true,
        };
    }
}
