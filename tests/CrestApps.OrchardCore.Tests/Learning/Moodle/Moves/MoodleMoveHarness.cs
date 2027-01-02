using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Migrations;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.FileStorage;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The move from Moodle over a real SQLite database, with backups of the Moodle lab and stub carriers.
/// </summary>
internal sealed class MoodleMoveHarness : IAsyncDisposable
{
    private readonly CalendarTestHarness _harness;
    private readonly TempFolder _folder;

    private MoodleMoveHarness(CalendarTestHarness harness, TempFolder folder, TestClock clock)
    {
        _harness = harness;
        _folder = folder;
        Clock = clock;
    }

    public TestClock Clock { get; }

    /// <summary>
    /// Gets the folder everything of the site is in.
    /// </summary>
    public string Folder => _folder.Path;

    public static async Task<MoodleMoveHarness> CreateAsync(IEnumerable<StubCarrierScript> scripts = null, Action<IServiceCollection> configure = null, Action<MoodleMoveOptions> options = null, Func<ISchemaBuilder, Task> createSchema = null, IIndexProvider[] indexProviders = null, string[] collections = null)
    {
        var folder = new TempFolder();
        var clock = new TestClock(new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc));
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddSingleton<IClock>(clock);
                services.AddImportLedger();
                services.AddMoodleMove();
                services.Configure<MoodleMoveOptions>(move =>
                {
                    move.BatchSize = 4;
                    options?.Invoke(move);
                });
                services.AddSingleton(new MoodleBackupLimits());
                services.AddSingleton(new ShellSettings { Name = "Default" });
                services.AddSingleton(Mock.Of<ITempDirectoryProvider>(provider => provider.GetRootDirectory() == Path.Combine(folder.Path, "temp")));
                services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                services.Replace(ServiceDescriptor.Singleton(provider => new MoodleSourceFiles(new FileSystemStore(Path.Combine(folder.Path, "stored"), NullLogger<FileSystemStore>.Instance), provider.GetRequiredService<IDataProtectionProvider>())));
                services.AddSingleton<IContentTransferFileStore>(new ContentTransferFileStore(new FileSystemStore(Path.Combine(folder.Path, "files"), NullLogger<FileSystemStore>.Instance)));

                foreach (var script in scripts ?? [])
                {
                    services.AddScoped<IMoodleRecordCarrier>(provider => new StubCarrier(script, provider, provider.GetRequiredService<ISession>()));
                }

                configure?.Invoke(services);
            },
            async schema =>
            {
                await new ImportLedgerMigrations(StoreOf(schema)) { SchemaBuilder = schema }.CreateAsync();
                await new MoodleMoveMigrations { SchemaBuilder = schema }.CreateAsync();

                if (createSchema is not null)
                {
                    await createSchema(schema);
                }
            },
            [
                new ImportLedgerEntryIndexProvider(),
                new ImportLedgerAliasIndexProvider(),
                new ImportRunIndexProvider(),
                new MoodleSourceIndexProvider(),
                new MoodleMappingIndexProvider(),
                new LeasedWorkItemIndexProvider<MoodleRun>(MoodleConstants.MoveCollectionName),
                .. indexProviders ?? [],
            ],
            [ImportLedgerConstants.CollectionName, MoodleConstants.MoveCollectionName, .. collections ?? []]);

        return new MoodleMoveHarness(harness, folder, clock);
    }

    public Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
        => _harness.RunAsync(work);

    /// <summary>
    /// Makes a source with courses of the lab.
    /// </summary>
    public async Task<string> AddSourceAsync(params string[] courses)
    {
        var source = await RunAsync(services => services.GetRequiredService<IMoodleSourceService>().CreateAsync(null, "admin", TestContext.Current.CancellationToken));

        foreach (var course in courses)
        {
            var added = await AddFileAsync(source.ItemId, MoodleLabBackups.PathOf("4.5", course));

            Assert.True(added.Succeeded, added.Error);
        }

        return source.ItemId;
    }

    public Task<MoodleSourceResult> AddFileAsync(string sourceId, string path)
        => RunAsync(async services =>
        {
            await using var stream = File.OpenRead(path);

            return await services.GetRequiredService<IMoodleSourceService>().AddFileAsync(sourceId, Path.GetFileName(path), stream, TestContext.Current.CancellationToken);
        });

    public Task<MoodleRunResult> StartAsync(string sourceId, bool isDryRun = false)
        => ChangeAsync(service => service.StartAsync(sourceId, isDryRun, "admin", TestContext.Current.CancellationToken));

    public Task<MoodleRunResult> ChangeAsync(Func<IMoodleRunService, Task<MoodleRunResult>> change)
        => RunAsync(services => change(services.GetRequiredService<IMoodleRunService>()));

    /// <summary>
    /// Lets the background task have a turn.
    /// </summary>
    public async Task<(int Done, int Failed)> WorkAsync()
    {
        var total = (Done: 0, Failed: 0);
        var turn = total;

        // One turn after the other until nothing is due, as after somebody pressed a button.
        do
        {
            turn = await RunAsync(services => services.GetRequiredService<LeasedWorkRunner<MoodleRun>>().RunDueAsync(TestContext.Current.CancellationToken));
            total = (total.Done + turn.Done, total.Failed + turn.Failed);
        }
        while (turn.Done + turn.Failed > 0);

        return total;
    }

    public Task<ImportRun> FindRunAsync(string runId)
        => RunAsync(async services => await services.GetRequiredService<IImportRunStore>().FindByIdAsync(runId, TestContext.Current.CancellationToken));

    public Task<MoodleRun> FindWorkAsync(string runId)
        => RunAsync(services => services.GetRequiredService<IMoodleRunStore>().FindAsync(runId, TestContext.Current.CancellationToken));

    public async Task<IReadOnlyList<string>> OutcomesAsync(string runId)
        => await RunAsync(async services =>
        {
            var (_, entries) = await services.GetRequiredService<IImportLedger>().PageAsync(new ImportLedgerQuery { RunId = runId }, 0, 1000, TestContext.Current.CancellationToken);

            return entries
                .OrderBy(entry => entry.SourceKind, StringComparer.Ordinal)
                .ThenBy(entry => int.Parse(entry.SourceId, CultureInfo.InvariantCulture))
                .Select(entry => $"{entry.SourceKind}{entry.SourceId}:{entry.Outcome}:{entry.Reason?.Code}")
                .ToList();
        });

    /// <summary>
    /// Carries all records of one kind in one batch, as a run does, and gives their outcomes.
    /// </summary>
    public Task<IReadOnlyList<string>> CarryAsync(string kind, IMoodleRecordSource source, IDictionary<string, string> answers = null, bool isDryRun = false, IEnumerable<string> only = null)
        => RunAsync(services => MoodleCarrying.CarryAsync(services, kind, source, answers, isDryRun, only));

    /// <summary>
    /// Finds what records became here.
    /// </summary>
    public Task<IReadOnlyDictionary<string, RecordRef>> FindTargetsAsync(IMoodleRecordSource source, string kind, params string[] ids)
        => RunAsync(services => new MoodleCarryContext(new ImportRun { ItemId = "look", SourceSystem = source.SiteKey }, source, null, services.GetRequiredService<IImportLedger>()).FindTargetsAsync(kind, ids, TestContext.Current.CancellationToken));

    /// <summary>
    /// Empties the ledger, as when the site stopped before it was written.
    /// </summary>
    public Task ForgetLedgerAsync()
        => RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            foreach (var entry in await session.Query<ImportLedgerEntry>(collection: ImportLedgerConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken))
            {
                session.Delete(entry, ImportLedgerConstants.CollectionName);
            }

            return true;
        });

    public async Task<IReadOnlyList<string>> TargetsAsync()
        => await RunAsync(async services => (await services.GetRequiredService<ISession>().Query<StubTarget>().ListAsync(TestContext.Current.CancellationToken)).Select(target => target.SourceId).Order(StringComparer.Ordinal).ToList());

    public async ValueTask DisposeAsync()
    {
        await _harness.DisposeAsync();
        _folder.Dispose();
    }

    private static IStore StoreOf(global::YesSql.Sql.ISchemaBuilder schema)
        => Mock.Of<IStore>(store => store.Configuration == new global::YesSql.Configuration
        {
            SqlDialect = schema.Dialect,
            TablePrefix = schema.TablePrefix,
            TableNameConvention = schema.TableNameConvention,
        });
}
