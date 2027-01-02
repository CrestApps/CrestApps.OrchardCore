using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer.Ledger;

/// <summary>
/// The import ledger over a real SQLite database with the tables its migration makes.
/// </summary>
internal sealed class ImportLedgerStoreHarness : IAsyncDisposable
{
    /// <summary>
    /// The system every key of the harness belongs to.
    /// </summary>
    public const string System = "Moodle/lab";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"crestapps-ledger-{Guid.NewGuid():N}.db");
    private readonly Mock<IClock> _clock = new();

    private ImportLedgerStoreHarness()
    {
        _clock.SetupGet(clock => clock.UtcNow).Returns(() => Now);
    }

    public DateTime Now { get; set; } = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    public IStore Store { get; private set; }

    public static async Task<ImportLedgerStoreHarness> CreateAsync()
    {
        var harness = new ImportLedgerStoreHarness();
        var cancellationToken = TestContext.Current.CancellationToken;

        harness.Store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={harness._databasePath};Pooling=False"));
        harness.Store.RegisterIndexes([new ImportLedgerEntryIndexProvider(), new ImportLedgerAliasIndexProvider(), new ImportRunIndexProvider()]);
        await harness.Store.InitializeAsync(cancellationToken);
        await harness.Store.InitializeCollectionAsync(ImportLedgerConstants.CollectionName, cancellationToken);

        await using var session = harness.Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        await new ImportLedgerMigrations(harness.Store) { SchemaBuilder = new SchemaBuilder(harness.Store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);

        return harness;
    }

    public static ExternalRecordKey Key(string kind, int id)
        => new(System, kind, id.ToString(global::System.Globalization.CultureInfo.InvariantCulture));

    public static ImportRun Run(string id, bool isDryRun = false)
        => new() { ItemId = id, Importer = "Moodle", SourceSystem = System, IsDryRun = isDryRun, CreatedUtc = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc) };

    public ImportLedger Ledger(ISession session)
        => new(session, Store, _clock.Object);

    public ImportRunStore Runs(ISession session)
        => new(session, Ledger(session), _clock.Object);

    /// <summary>
    /// Writes outcomes down in a unit of work of their own.
    /// </summary>
    public async Task RecordAsync(ImportRun run, params ImportLedgerResult[] results)
    {
        await using var session = Store.CreateSession();

        await Ledger(session).RecordAsync(run, results, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Asks the ledger in a unit of work of its own.
    /// </summary>
    public async Task<T> ReadAsync<T>(Func<ImportLedger, Task<T>> read)
    {
        await using var session = Store.CreateSession();

        return await read(Ledger(session));
    }

    /// <summary>
    /// Changes the ledger in a unit of work of its own.
    /// </summary>
    public async Task<T> ChangeAsync<T>(Func<ImportLedger, Task<T>> change)
    {
        await using var session = Store.CreateSession();

        var result = await change(Ledger(session));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(Store, _databasePath);

        return ValueTask.CompletedTask;
    }
}
