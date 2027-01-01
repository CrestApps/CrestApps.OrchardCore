using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Migrations;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.FileStorage;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Modules;
using YesSql;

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

    public static async Task<MoodleMoveHarness> CreateAsync(IEnumerable<StubCarrierScript> scripts = null, Action<IServiceCollection> configure = null, Action<MoodleMoveOptions> options = null)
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
            },
            [
                new ImportLedgerEntryIndexProvider(),
                new ImportRunIndexProvider(),
                new MoodleSourceIndexProvider(),
                new MoodleMappingIndexProvider(),
                new LeasedWorkItemIndexProvider<MoodleRun>(MoodleConstants.MoveCollectionName),
            ],
            [ImportLedgerConstants.CollectionName, MoodleConstants.MoveCollectionName]);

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
    public Task<(int Done, int Failed)> WorkAsync()
        => RunAsync(services => services.GetRequiredService<LeasedWorkRunner<MoodleRun>>().RunDueAsync(TestContext.Current.CancellationToken));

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
