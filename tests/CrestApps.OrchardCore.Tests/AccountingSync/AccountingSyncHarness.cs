using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// The accounting sync on a real SQLite store and the real leased work queue, with a fake accounting package, invoices
/// and credit notes kept in memory, and a ledger that records payments like the Transactions module: one payment event
/// per call, with its reference.
/// </summary>
internal sealed class AccountingSyncHarness : IAsyncDisposable
{
    public const string ProviderName = FakeAccountingProvider.TechnicalName;

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"accounting-sync-{Guid.NewGuid():N}.db");
    private readonly AccountingSyncSettings _settings = new();
    private ServiceProvider _provider;

    private AccountingSyncHarness()
    {
    }

    public IStore Store { get; private set; }

    public MutableTestClock Clock { get; } = new(new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc));

    public FakeAccountingProvider Provider { get; } = new();

    public ConcurrentDictionary<string, Invoice> Invoices { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, CreditNote> CreditNotes { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, Transaction> Transactions { get; } = new(StringComparer.Ordinal);

    public FakeLedger Ledger { get; private set; }

    public RecordingObserver Observer { get; } = new();

    // A site's settings are read once per load and cache what they deserialize, so each change makes new ones.
    public SiteSettings Site { get; private set; } = new();

    public KeyedDistributedLock Locks { get; } = new();

    public List<IPrepaidRevenueSource> PrepaidSources { get; } = [];

    public RecordingPaymentIssues PaymentIssues { get; } = new();

    public static async Task<AccountingSyncHarness> CreateAsync(Action<AccountingSyncSettings> configure = null, bool withPaymentIssues = true)
    {
        var harness = new AccountingSyncHarness();

        await harness.InitializeAsync(configure, withPaymentIssues);

        return harness;
    }

    public AsyncServiceScope CreateScope()
        => _provider.CreateAsyncScope();

    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _provider.CreateAsyncScope();

        return await work(scope.ServiceProvider);
    }

    /// <summary>
    /// Runs one entry now, and returns it as it is afterwards.
    /// </summary>
    public async Task<AccountingSyncEntry> RunEntryAsync(string entryId)
    {
        await RunAsync(async services =>
        {
            await services.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>().RunAsync([entryId]);

            return true;
        });

        return (await ListEntriesAsync()).Single(entry => entry.ItemId == entryId);
    }

    /// <summary>
    /// Runs what is due, and returns how many entries were tried.
    /// </summary>
    public async Task<int> RunDueAsync()
    {
        var (done, failed) = await RunAsync(services => services.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>().RunDueAsync(TestContext.Current.CancellationToken));

        return done + failed;
    }

    public async Task<IReadOnlyList<AccountingSyncEntry>> ListEntriesAsync()
    {
        await using var session = Store.CreateSession();

        return (await session.Query<AccountingSyncEntry, AccountingSyncEntryIndex>(collection: AccountingSyncConstants.LogCollectionName).ListAsync(TestContext.Current.CancellationToken)).ToList();
    }

    public async Task<IReadOnlyList<AccountingMapping>> ListMappingsAsync()
    {
        await using var session = Store.CreateSession();

        return (await session.Query<AccountingMapping, AccountingMappingIndex>(collection: AccountingSyncConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken)).ToList();
    }

    public void Configure(Action<AccountingSyncSettings> configure)
    {
        configure(_settings);

        var site = new SiteSettings();

        site.Put(_settings);
        Site = site;
    }

    public Invoice AddIssuedInvoice(string id, string number, decimal total, DateOnly? issueDate = null)
    {
        var transaction = new Transaction { ItemId = $"tx-{id}", Currency = "USD" };
        var invoice = new Invoice
        {
            ItemId = id,
            Number = number,
            Status = InvoiceStatus.Open,
            TransactionId = transaction.ItemId,
            Currency = "USD",
            IssueDate = issueDate ?? new DateOnly(2026, 11, 16),
            DueDate = new DateOnly(2026, 12, 16),
            BillTo = new DocumentParty
            {
                Party = new PartyRef("Account", "acme"),
                Contact = ContactInfo.From("Acme Corporation", "billing@acme.test", null),
            },
            Lines =
            [
                new DocumentLine { Id = "line-1", Kind = DocumentLineKind.Service, Name = "Managed services", Quantity = 1m, UnitPrice = total, Net = total, Total = total },
            ],
            Totals = new DocumentTotals { Subtotal = total, Total = total },
        };

        Invoices[id] = invoice;
        Transactions[transaction.ItemId] = transaction;

        return invoice;
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(Store, _databasePath);
    }

    private async Task InitializeAsync(Action<AccountingSyncSettings> configure, bool withPaymentIssues)
    {
        Store = await CreateStoreAsync(_databasePath);
        Ledger = new FakeLedger(Transactions, Clock);

        Configure(settings =>
        {
            settings.ProviderName = ProviderName;
            settings.DefaultItemId = "item-default";
            configure?.Invoke(settings);
        });

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(() => Site);

        var invoices = new Mock<IInvoiceManager>();

        invoices.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id is not null && Invoices.TryGetValue(id, out var invoice) ? invoice : null));
        invoices.Setup(manager => manager.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<InvoiceQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new global::CrestApps.Core.Models.PageResult<Invoice> { Count = Invoices.Count, Entries = Invoices.Values.Where(invoice => invoice.Status != InvoiceStatus.Draft).ToList() });

        var creditNotes = new Mock<ICreditNoteStore>();

        creditNotes.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id is not null && CreditNotes.TryGetValue(id, out var note) ? note : null));

        creditNotes.Setup(store => store.ListIssuedAsync(It.IsAny<DateTime?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DateTime? _, int skip, int take, CancellationToken _) => [.. CreditNotes.Values
                .Where(note => note.Status != CreditNoteStatus.Draft)
                .OrderBy(note => note.ItemId, StringComparer.Ordinal)
                .Skip(skip)
                .Take(take)
                .Select(note => new IssuedDocument(note.ItemId, note.Status == CreditNoteStatus.Void))]);

        var invoiceStore = new Mock<IInvoiceStore>();

        invoiceStore.Setup(store => store.ListIssuedAsync(It.IsAny<DateTime?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DateTime? _, int skip, int take, CancellationToken _) => [.. Invoices.Values
                .Where(invoice => invoice.Status != InvoiceStatus.Draft)
                .OrderBy(invoice => invoice.ItemId, StringComparer.Ordinal)
                .Skip(skip)
                .Take(take)
                .Select(invoice => new IssuedDocument(invoice.ItemId, invoice.Status == InvoiceStatus.Void))]);

        var transactions = new Mock<ITransactionManager>();

        transactions.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id is not null && Transactions.TryGetValue(id, out var transaction) ? transaction : null));

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddSingleton(Store);
        services.AddScoped(_ => Store.CreateSession());
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => Clock.UtcNow, TimeSpan.FromHours(-5)));
        services.AddSingleton<IDistributedLock>(Locks);
        services.AddSingleton(siteService.Object);
        services.AddSingleton(invoices.Object);
        services.AddSingleton(invoiceStore.Object);
        services.AddSingleton(creditNotes.Object);
        services.AddSingleton(transactions.Object);
        var commands = new Mock<ITransactionCommandService>();

        commands.Setup(service => service.RecordPaymentAsync(It.IsAny<string>(), It.IsAny<TransactionPaymentRequest>(), It.IsAny<CancellationToken>()))
            .Returns((string id, TransactionPaymentRequest request, CancellationToken token) => Ledger.RecordPaymentAsync(id, request, token));

        services.AddSingleton(commands.Object);
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton<IAccountingProvider>(Provider);
        services.AddSingleton<IAccountingSyncObserver>(Observer);
        services.AddScoped<IEnumerable<IPrepaidRevenueSource>>(_ => PrepaidSources);

        if (withPaymentIssues)
        {
            services.AddSingleton<IPaymentIssueRecorder>(PaymentIssues);
        }

        services.AddAccountingSyncCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<global::CrestApps.Core.Services.ICatalogEntryHandler<AccountingMapping>, AccountingMappingHandler>());

        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration =>
        {
            configuration.UseSqLite($"Data Source={databasePath};Pooling=False");
            configuration.ContentSerializer = new global::YesSql.Serialization.DefaultContentJsonSerializer(JOptions.Default);
        });

        store.RegisterIndexes(AccountingSyncIndexSchema.IndexProviders());
        await store.InitializeAsync(TestContext.Current.CancellationToken);
        await store.InitializeCollectionAsync(AccountingSyncConstants.CollectionName, TestContext.Current.CancellationToken);
        await store.InitializeCollectionAsync(AccountingSyncConstants.LogCollectionName, TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);

        await AccountingSyncIndexSchema.CreateAsync(new SchemaBuilder(store.Configuration, transaction));
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }
}

/// <summary>
/// A fake accounting package: it keeps what it was sent, honors the idempotency key of each create like the packages
/// do, can be taken down, and answers payment reads with the payments set on it.
/// </summary>
internal sealed class FakeAccountingProvider : IAccountingProvider
{
    public const string TechnicalName = "FakeBooks";

    private readonly ConcurrentDictionary<string, string> _createdIds = new(StringComparer.Ordinal);
    private int _documentNumber;

    public string Name => TechnicalName;

    public string DisplayName => "Fake Books";

    public string WebhookSignatureHeader => "x-fake-signature";

    public string WebhookSignatureScheme => AccountingSyncConstants.HmacSha256Base64Scheme;

    /// <summary>
    /// Gets or sets how many of the next calls fail as if the package were down.
    /// </summary>
    public int FailNextCalls { get; set; }

    /// <summary>
    /// Gets or sets how many of the next documents fail as if the package went down after the customer was made.
    /// </summary>
    public int FailNextDocuments { get; set; }

    public ConcurrentDictionary<string, AccountingDocument> Documents { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<AccountingDocument> CreateCalls { get; } = new();

    public ConcurrentQueue<AccountingJournal> Journals { get; } = new();

    public ConcurrentQueue<(string ExternalId, string IdempotencyKey)> Voids { get; } = new();

    public ConcurrentDictionary<string, AccountingPayment> Payments { get; } = new(StringComparer.Ordinal);

    public int PaymentReads;

    public Task<string> GetNotReadyReasonAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<string>(null);

    public Task<AccountingCallResult> FindOrCreateCustomerAsync(AccountingCustomer customer, CancellationToken cancellationToken = default)
        => Task.FromResult(Down() ?? AccountingCallResult.Success($"cust-{customer.LocalId}", customer.Name));

    public Task<AccountingCallResult> FindOrCreateItemAsync(AccountingItem item, CancellationToken cancellationToken = default)
        => Task.FromResult(Down() ?? AccountingCallResult.Success($"item-{item.LocalId}", item.Name));

    public Task<AccountingCallResult> CreateDocumentAsync(AccountingDocument document, CancellationToken cancellationToken = default)
    {
        CreateCalls.Enqueue(document);

        if (FailNextDocuments > 0)
        {
            FailNextDocuments--;
            FailNextCalls++;
        }

        if (Down() is { } down)
        {
            return Task.FromResult(down);
        }

        // Like the packages' idempotency keys: the same key gives back the document created the first time.
        var externalId = _createdIds.GetOrAdd(document.IdempotencyKey, _ =>
        {
            Documents[document.IdempotencyKey] = document;

            return $"ext-{Interlocked.Increment(ref _documentNumber)}";
        });

        return Task.FromResult(AccountingCallResult.Success(externalId, $"EXT-{document.Number}"));
    }

    public Task<AccountingCallResult> VoidInvoiceAsync(string externalId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (Down() is { } down)
        {
            return Task.FromResult(down);
        }

        Voids.Enqueue((externalId, idempotencyKey));

        return Task.FromResult(AccountingCallResult.Success(externalId));
    }

    public Task<AccountingCallResult> CreateJournalAsync(AccountingJournal journal, CancellationToken cancellationToken = default)
    {
        if (Down() is { } down)
        {
            return Task.FromResult(down);
        }

        Journals.Enqueue(journal);

        return Task.FromResult(AccountingCallResult.Success($"journal-{Journals.Count}", null));
    }

    public Task<AccountingPaymentsResult> GetPaymentsAsync(AccountingWebhookChange change, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref PaymentReads);

        if (Down() is { } down)
        {
            return Task.FromResult(AccountingPaymentsResult.Failure(down.Error, down.CanRetry));
        }

        var payments = change.Kind == AccountingSyncConstants.ChangeKinds.Payment
            ? Payments.TryGetValue(change.ExternalId, out var payment) ? [payment] : []
            : Payments.Values.Where(item => item.Applications.Any(application => application.InvoiceExternalId == change.ExternalId)).ToList();

        return Task.FromResult(AccountingPaymentsResult.Success(payments));
    }

    public IReadOnlyList<AccountingWebhookChange> ReadWebhook(string body)
        => body.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('|'))
            .Select(parts => new AccountingWebhookChange(parts[0], parts[1], parts.Length > 2 ? parts[2] : null))
            .ToList();

    private AccountingCallResult Down()
    {
        if (FailNextCalls <= 0)
        {
            return null;
        }

        FailNextCalls--;

        return AccountingCallResult.Failure("The accounting package is unavailable (503).", canRetry: true);
    }
}

/// <summary>
/// A ledger that records payments like the Transactions module: under no lock of its own, it appends one payment event
/// per call with the reference it was given, so only the caller keeps a payment once.
/// </summary>
internal sealed class FakeLedger
{
    private readonly ConcurrentDictionary<string, Transaction> _transactions;
    private readonly IClock _clock;
    private int _calls;

    public FakeLedger(ConcurrentDictionary<string, Transaction> transactions, IClock clock)
    {
        _transactions = transactions;
        _clock = clock;
    }

    public int RecordPaymentCalls => _calls;

    /// <summary>
    /// Gets or sets what an invoice still owes, or <see langword="null"/> for enough: like the module, a payment is
    /// recorded up to that, and the rest is given back to the caller.
    /// </summary>
    public decimal? Owed { get; set; }

    public async Task<TransactionCommandResult> RecordPaymentAsync(string transactionId, TransactionPaymentRequest request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);

        // Others run between the read and the write, as they do during a database round trip.
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();

        var transaction = _transactions[transactionId];
        var applied = Math.Min(request.Amount, Owed ?? request.Amount);

        lock (transaction)
        {
            transaction.Events.Add(new TransactionEvent
            {
                Id = Guid.NewGuid().ToString("n"),
                CreatedUtc = _clock.UtcNow,
                Type = TransactionEventType.PaymentRecorded,
                Amount = applied,
                Reference = request.Reference,
                ReceivedUtc = request.ReceivedUtc,
                PaymentMethod = request.PaymentMethod,
            });
        }

        return new TransactionCommandResult { Transaction = transaction, UnappliedAmount = request.Amount - applied };
    }
}

internal sealed class RecordingObserver : IAccountingSyncObserver
{
    public ConcurrentQueue<AccountingSyncEntry> Completed { get; } = new();

    public ConcurrentQueue<AccountingSyncEntry> Failed { get; } = new();

    public ConcurrentQueue<(string InvoiceId, decimal Amount)> PaymentsImported { get; } = new();

    public Task CompletedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
    {
        Completed.Enqueue(entry);

        return Task.CompletedTask;
    }

    public Task PaymentImportedAsync(AccountingSyncEntry entry, AccountingPayment payment, string invoiceId, decimal amount, CancellationToken cancellationToken = default)
    {
        PaymentsImported.Enqueue((invoiceId, amount));

        return Task.CompletedTask;
    }

    public Task FailedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
    {
        Failed.Enqueue(entry);

        return Task.CompletedTask;
    }
}

/// <summary>
/// The payment issues recorded, or refused when saving them is made to fail.
/// </summary>
internal sealed class RecordingPaymentIssues : IPaymentIssueRecorder
{
    public ConcurrentQueue<PaymentIssue> Issues { get; } = new();

    public bool Fails { get; set; }

    public Task<bool> RecordAsync(PaymentIssue issue, CancellationToken cancellationToken = default)
    {
        if (Fails)
        {
            return Task.FromResult(false);
        }

        Issues.Enqueue(issue);

        return Task.FromResult(true);
    }
}

internal sealed class MutableTestClock : IClock
{
    public MutableTestClock(DateTime utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTime UtcNow { get; set; }

    public ITimeZone[] GetTimeZones() => [];

    public ITimeZone GetTimeZone(string timeZoneId) => null;

    public ITimeZone GetSystemTimeZone() => null;

    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => dateTimeOffset;
}

internal sealed class PassThroughStringLocalizer<T> : IStringLocalizer<T>
{
    public LocalizedString this[string name] => new(name, name);

    public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}
