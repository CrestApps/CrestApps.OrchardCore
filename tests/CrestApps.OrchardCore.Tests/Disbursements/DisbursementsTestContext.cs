using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Handlers;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Tests.Banking;
using CrestApps.OrchardCore.Tests.Checks;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Disbursements;

/// <summary>
/// The disbursement services over in-memory stores, on top of the bank account and check services, with the manual,
/// bank file and check providers and the prenote verifier.
/// </summary>
internal sealed class DisbursementsTestContext
{
    public const string OriginRoutingNumber = BankingTestContext.ValidRoutingNumber;

    public DisbursementsTestContext(params IDisbursementProvider[] extraProviders)
        : this(_ => extraProviders)
    {
    }

    public DisbursementsTestContext(Func<DisbursementsTestContext, IEnumerable<IDisbursementProvider>> extraProviders)
    {
        Checks = new ChecksTestContext();

        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => Banking.Now);

        Store = new InMemoryDisbursementStore();
        BatchStore = new InMemoryDisbursementBatchStore();
        Files = new InMemoryDisbursementFileStore();
        Observer = new RecordingDisbursementObserver();
        BatchObserver = new RecordingDisbursementBatchObserver();
        Manager = new DisbursementManager(Store, [new DisbursementHandler(clock.Object)], NullLogger<CatalogManager<Disbursement>>.Instance);
        Batches = new DisbursementBatchManager(BatchStore, [new DisbursementBatchHandler(clock.Object)], NullLogger<CatalogManager<DisbursementBatch>>.Instance);

        Ach = new AchOriginationTestContext(Checks, Numbers, Locks);

        var services = new ServiceCollection();

        services.AddSingleton<IBankAccountManager>(Banking.Manager);
        services.AddSingleton<IBankAccountService>(Banking.Service);
        services.AddSingleton<IDisbursementManager>(Manager);
        services.AddSingleton<IDisbursementService>(provider => Service);
        services.AddSingleton<IDisbursementBatchManager>(Batches);
        services.AddSingleton<IDisbursementBatchObserver>(BatchObserver);
        services.AddSingleton<IAchOriginatorProfileService>(Ach.ProfileService);
        services.AddSingleton<global::OrchardCore.Locking.Distributed.IDistributedLock>(Locks);
        Services = services.BuildServiceProvider();
        Ach.Handlers.Add(new DisbursementAchEntryHandler(Services, RecipeRoundTrip.Localizer<DisbursementAchEntryHandler>()));
        Ach.Observers.Add(new DisbursementAchFileObserver(Batches));

        Providers = new List<IDisbursementProvider>
        {
            new ManualDisbursementProvider(RecipeRoundTrip.Localizer<ManualDisbursementProvider>()),
            new NachaDisbursementProvider(Banking.Manager, Batches, Ach.ProfileService, Ach.FileService, Ach.Items, new global::CrestApps.OrchardCore.Ach.Services.FederalReserveBankingCalendar(), Checks.LocalClock, clock.Object, RecipeRoundTrip.Localizer<NachaDisbursementProvider>()),
            new CheckDisbursementProvider(Checks.Service, RecipeRoundTrip.Localizer<CheckDisbursementProvider>()),
        };
        Providers.AddRange(extraProviders(this));

        Service = new DisbursementService(
            Manager,
            Batches,
            BatchStore,
            Files,
            Banking.Manager,
            Providers,
            [Observer, new NachaPrenoteObserver(Banking.Manager, Banking.Service)],
            Banking.HttpContextAccessor,
            Locks,
            new NoopDisbursementCommitter(),
            Checks.LocalClock,
            clock.Object,
            Logger,
            RecipeRoundTrip.Localizer<DisbursementService>(),
            [BatchObserver]);

        Registrar = new DisbursementBatchFileRegistrar(Ach.FileService, Ach.ProfileService, Manager, Files, Banking.Manager);

        Banking.Usages.Add(new DisbursementBankAccountUsage(Store, RecipeRoundTrip.Localizer<DisbursementBankAccountUsage>()));
        Checks.Observers.Add(new CheckDisbursementObserver(Services));
    }

    public ChecksTestContext Checks { get; }

    /// <summary>
    /// Gets the number sequences the bank file provider takes its trace numbers from.
    /// </summary>
    public InMemoryNumberSequence Numbers { get; } = new();

    /// <summary>
    /// Gets the locks of keys and batches, held in memory.
    /// </summary>
    public KeyedDistributedLock Locks { get; } = new();

    /// <summary>
    /// Gets the providers the service sends batches through: the built-in ones and those the test gave.
    /// </summary>
    public List<IDisbursementProvider> Providers { get; }

    /// <summary>
    /// Gets ACH Origination, whose files and returns the bank file provider goes through.
    /// </summary>
    public AchOriginationTestContext Ach { get; }

    public BankingTestContext Banking => Checks.Banking;

    public InMemoryDisbursementStore Store { get; }

    public InMemoryDisbursementBatchStore BatchStore { get; }

    public InMemoryDisbursementFileStore Files { get; }

    public RecordingDisbursementObserver Observer { get; }

    public RecordingDisbursementBatchObserver BatchObserver { get; }

    public DisbursementManager Manager { get; }

    public DisbursementBatchManager Batches { get; }

    public DisbursementService Service { get; }

    public RecordingLogger<DisbursementService> Logger { get; } = new();

    /// <summary>
    /// Gets what records the file of a batch released before files were recorded.
    /// </summary>
    public DisbursementBatchFileRegistrar Registrar { get; }

    public IServiceProvider Services { get; }

    public NachaPrenoteVerifier PrenoteVerifier()
        => new(Services, RecipeRoundTrip.Localizer<NachaPrenoteVerifier>());

    /// <summary>
    /// Forgets the recorded files, as if every batch was released before files were recorded.
    /// </summary>
    public void ForgetFiles()
    {
        Ach.Files.Entries.Clear();
        Ach.Entries.Entries.Clear();
        Ach.Contents.Contents.Clear();
    }

    /// <summary>
    /// Records that a person uploaded the bank file of a released batch.
    /// </summary>
    public async Task SendFileAsync(DisbursementBatch batch)
    {
        var file = Ach.Files.Entries.Single(entry => entry.GroupId == batch.ItemId && entry.Status == AchFileStatus.Created);
        var result = await Ach.FileService.MarkTransmittedAsync(file.ItemId, "pat");

        Assert.True(result.Succeeded, result.Message);
    }

    /// <summary>
    /// Adds one of the business's accounts, set up for bank files.
    /// </summary>
    public async Task<BankAccount> OriginAsync(bool offset = false)
    {
        var account = await Banking.CreateAsync("900000001", name: "Payroll funding");

        await Ach.OriginatorAsync(account, offset);

        return account;
    }

    /// <summary>
    /// Adds a payee's account, verified unless asked.
    /// </summary>
    public async Task<BankAccount> PayeeAsync(string accountNumber = "123456789", bool verified = true, string staffId = "pat")
    {
        var account = await Banking.CreateAsync(accountNumber, new PartyRef("Staff", staffId), "Pay account");

        if (verified)
        {
            Assert.True(await Banking.Service.ChangeStatusAsync(account, BankAccountStatus.Verified, "Called the bank"));
        }

        return account;
    }

    /// <summary>
    /// Imports a bank's file that returns the payment with a trace number, and a notice of change when the test gives
    /// the corrected data. The payment's file is recorded as sent first, as a bank answers only what it got.
    /// </summary>
    public async Task<AchReturnImportResult> ReturnAsync(Disbursement disbursement, string code, string correctedData = null, SourceAccessFilter access = null, bool applyNotices = true, bool markSent = true)
    {
        foreach (var file in Ach.Files.Entries.Where(entry => markSent && entry.GroupId == disbursement.BatchId && entry.Status == AchFileStatus.Created).ToList())
        {
            await Ach.FileService.MarkTransmittedAsync(file.ItemId, "pat");
        }

        return await Ach.ReturnService.ImportAsync(new AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(new AchReturnFiles.Line(disbursement.TraceNumber, code, (long)(disbursement.Amount * 100), CorrectedData: correctedData)),
            FileName = "returns.txt",
            ApplyNotices = applyNotices,
            Access = access,
        }, TestContext.Current.CancellationToken);
    }

    public async Task<Disbursement> AchAsync(BankAccount origin, BankAccount payee, decimal amount = 1250.50m, string sourceId = "statement-1", string scope = null)
    {
        var result = await Service.CreateAsync(new DisbursementRequest
        {
            Payee = payee.Owner,
            PayeeName = "Pat Doe",
            Amount = amount,
            Method = "Ach",
            SourceBankAccountId = origin.ItemId,
            DestinationBankAccountId = payee.ItemId,
            SourceKind = "PayStatement",
            SourceId = sourceId,
            AccessScope = scope,
        });

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Disbursement;
    }
}

/// <summary>
/// Disbursements held in memory.
/// </summary>
internal sealed class InMemoryDisbursementStore : InMemoryCatalog<Disbursement>, IDisbursementStore
{
    /// <summary>
    /// Gets or sets how long a read by key waits first, so a test can run two requests into each other.
    /// </summary>
    public TimeSpan FindDelay { get; set; }

    public async Task<Disbursement> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (FindDelay > TimeSpan.Zero)
        {
            await Task.Delay(FindDelay, cancellationToken);
        }

        lock (Entries)
        {
            return Entries.FirstOrDefault(entry => entry.IdempotencyKey == key);
        }
    }

    public Task<Disbursement> FindByTraceNumberAsync(string traceNumber, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(entry => entry.TraceNumber == traceNumber));

    public Task<Disbursement> FindByCheckIdAsync(string checkId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(entry => entry.CheckId == checkId));

    public Task<IReadOnlyList<Disbursement>> ListBySourceAsync(string sourceKind, string sourceId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Disbursement>>(Entries.Where(entry => entry.SourceKind == sourceKind && entry.SourceId == sourceId).ToList());

    public Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Any(entry => entry.SourceBankAccountId == bankAccountId || entry.DestinationBankAccountId == bankAccountId));

    public Task<(int Count, IReadOnlyList<Disbursement> Disbursements)> ListPageAsync(DisbursementQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        // The database runs SourceAccessExpressions; DisbursementStoreTests proves it agrees with this rule on SQLite.
        var matching = Entries
            .Where(entry => (query.Access ?? global::CrestApps.OrchardCore.SourceAccess.SourceAccessFilter.Unrestricted).Allows(entry))
            .Where(entry => query.Status is null || entry.Status == query.Status)
            .Where(entry => string.IsNullOrEmpty(query.BatchId) || entry.BatchId == query.BatchId)
            .ToList();
        var ordered = query.OldestFirst ? matching.OrderBy(entry => entry.CreatedUtc) : matching.OrderByDescending(entry => entry.CreatedUtc);

        return Task.FromResult<(int, IReadOnlyList<Disbursement>)>((matching.Count, ordered.Skip(skip).Take(take).ToList()));
    }
}

/// <summary>
/// Disbursement batches held in memory.
/// </summary>
internal sealed class InMemoryDisbursementBatchStore : InMemoryCatalog<DisbursementBatch>, IDisbursementBatchStore
{
    public Task<DisbursementBatch> ReloadAsync(string id, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(batch => batch.ItemId == id));

    public Task<IReadOnlyList<DisbursementBatch>> ListReleasedAsync(string provider, DateTime releasedAfterUtc, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<DisbursementBatch>>(Entries.Where(entry => entry.Provider == provider && entry.ReleasedUtc > releasedAfterUtc).OrderBy(entry => entry.ReleasedUtc).ToList());

    public Task<int> CountReleasedAsync(string sourceBankAccountId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Count(entry => entry.SourceBankAccountId == sourceBankAccountId && entry.ReleasedUtc >= fromUtc && entry.ReleasedUtc < toUtc));

    public Task<IReadOnlyList<DisbursementBatch>> ListToSettleAsync(DateTime releasedBeforeUtc, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<DisbursementBatch>>(Entries.Where(entry => entry.Status == DisbursementBatchStatus.Released && entry.ReleasedUtc < releasedBeforeUtc).Take(take).ToList());

    public Task<(int Count, IReadOnlyList<DisbursementBatch> Batches)> ListPageAsync(DisbursementBatchStatus? status, int skip, int take, CancellationToken cancellationToken = default)
        => ListPageAsync(status, global::CrestApps.OrchardCore.SourceAccess.SourceAccessFilter.Unrestricted, skip, take, cancellationToken);

    // The database runs SourceAccessExpressions on the batch index; DisbursementStoreTests proves it agrees on SQLite.
    public Task<(int Count, IReadOnlyList<DisbursementBatch> Batches)> ListPageAsync(DisbursementBatchStatus? status, global::CrestApps.OrchardCore.SourceAccess.SourceAccessFilter access, int skip, int take, CancellationToken cancellationToken = default)
    {
        var filter = access ?? global::CrestApps.OrchardCore.SourceAccess.SourceAccessFilter.Unrestricted;
        var matching = Entries.Where(entry => (status is null || entry.Status == status) && (string.IsNullOrEmpty(entry.SourceKind) || filter.Allows(entry.SourceKind, entry.AccessScope))).OrderByDescending(entry => entry.CreatedUtc).ToList();

        return Task.FromResult<(int, IReadOnlyList<DisbursementBatch>)>((matching.Count, matching.Skip(skip).Take(take).ToList()));
    }
}

/// <summary>
/// Batch files held in memory.
/// </summary>
internal sealed class InMemoryDisbursementFileStore : IDisbursementFileStore
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public Task WriteAsync(string batchId, byte[] content)
    {
        Files[batchId] = content;

        return Task.CompletedTask;
    }

    public Task<byte[]> ReadAsync(string batchId, CancellationToken cancellationToken = default)
        => Task.FromResult(Files.GetValueOrDefault(batchId));
}

/// <summary>
/// Records the disbursement changes it is told about.
/// </summary>
internal sealed class RecordingDisbursementObserver : IDisbursementObserver
{
    public List<DisbursementChange> Changes { get; } = [];

    public Task OnChangedAsync(DisbursementChange change, CancellationToken cancellationToken = default)
    {
        Changes.Add(change);

        return Task.CompletedTask;
    }
}

internal sealed class RecordingDisbursementBatchObserver : IDisbursementBatchObserver
{
    public List<DisbursementBatchChange> Changes { get; } = [];

    public List<DisbursementImportResult> Returns { get; } = [];

    public Task OnChangedAsync(DisbursementBatchChange change, CancellationToken cancellationToken = default)
    {
        Changes.Add(change);

        return Task.CompletedTask;
    }

    public Task OnReturnsAppliedAsync(DisbursementImportResult result, string actor, CancellationToken cancellationToken = default)
    {
        Returns.Add(result);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Nothing to commit: the stores are in memory.
/// </summary>
internal sealed class NoopDisbursementCommitter : IDisbursementCommitter
{
    public Task CommitAsync(CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
