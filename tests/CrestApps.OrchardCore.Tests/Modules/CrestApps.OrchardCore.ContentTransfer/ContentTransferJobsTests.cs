using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Jobs;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Jobs;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

/// <summary>
/// The scheduled jobs start a run for each file instead of processing them one after the other: a schedule queues nothing
/// while its last run executes, so one large file held up every other one.
/// </summary>
public sealed class ContentTransferJobsTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-transfer-jobs-{Guid.NewGuid():N}.db");
    private readonly RecordingJobManager _jobs = new();
    private IStore _store;
    private ServiceProvider _services;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new ContentTransferEntryIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using var session = _store.CreateSession();
        await new ContentTransferMigrations(NullLogger<ContentTransferMigrations>.Instance)
        {
            SchemaBuilder = new SchemaBuilder(_store.Configuration, await session.BeginTransactionAsync(cancellationToken)),
        }.CreateAsync();

        Entry[] entries =
        [
            new("import-new", ContentTransferDirection.Import, ContentTransferEntryStatus.New),
            new("import-running", ContentTransferDirection.Import, ContentTransferEntryStatus.Processing),
            new("import-done", ContentTransferDirection.Import, ContentTransferEntryStatus.Completed),
            new("export-new", ContentTransferDirection.Export, ContentTransferEntryStatus.New),
            new("export-done", ContentTransferDirection.Export, ContentTransferEntryStatus.Completed),
        ];

        foreach (var entry in entries)
        {
            await session.SaveAsync(new ContentTransferEntry { EntryId = entry.Id, ContentType = "Article", Direction = entry.Direction, Status = entry.Status, CreatedUtc = DateTime.UnixEpoch }, cancellationToken: cancellationToken);
        }

        await session.SaveChangesAsync(cancellationToken);

        _services = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _store.CreateSession())
            .AddSingleton<IJobManager>(_jobs)
            .BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);
    }

    [Fact]
    public Task EachImportThatIsLeft_GetsARunOfItsOwn()
        => AssertQueuedAsync(new ImportFilesJob(), nameof(ImportFileJob), "import-new", "import-running");

    [Fact]
    public Task EachExportThatIsLeft_GetsARunOfItsOwn()
        => AssertQueuedAsync(new ExportFilesJob(), nameof(ExportFileJob), "export-new");

    private async Task AssertQueuedAsync(IJob job, string jobName, params string[] entryIds)
    {
        // Act
        await using var scope = _services.CreateAsyncScope();
        await job.RunAsync(scope.ServiceProvider, TestContext.Current.CancellationToken);

        // Assert
        Assert.All(_jobs.Requests, request => Assert.Equal(jobName, request.JobName));
        Assert.Equal(entryIds, _jobs.Requests.Select(request => Assert.IsType<ContentTransferEntryJobParameters>(request.Parameters).EntryId).Order());

        // Asking again for one whose run still waits or executes gets that run.
        Assert.Equal(entryIds, _jobs.Requests.Select(request => request.Request.DeduplicationKey).Order());
    }

    private sealed record Entry(string Id, ContentTransferDirection Direction, ContentTransferEntryStatus Status);
}
