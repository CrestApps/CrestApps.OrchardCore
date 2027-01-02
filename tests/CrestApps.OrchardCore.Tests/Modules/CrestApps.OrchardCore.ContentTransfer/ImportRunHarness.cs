using System.Text;
using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.FileFormats;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Entities;
using OrchardCore.FileStorage;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ImportContentContext = CrestApps.OrchardCore.ContentTransfer.ImportContentContext;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

/// <summary>
/// A whole import of a CSV file with a <c>Title</c> column over a real SQLite store: the scheduled task's own runs, locks,
/// batches and saved progress. The content manager saves each item in the run's session, so a batch that is rolled back
/// leaves nothing, and it counts each time it was asked to save a row, as a mail or a call a content handler makes would be.
/// </summary>
internal sealed class ImportRunHarness : IAsyncDisposable
{
    /// <summary>
    /// The id of the import.
    /// </summary>
    public const string EntryId = "import-1";

    /// <summary>
    /// The content type of the items.
    /// </summary>
    public const string ContentType = "Article";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"crestapps-import-{Guid.NewGuid():N}.db");
    private readonly Dictionary<string, Exception> _failOnce = new(StringComparer.Ordinal);
    private readonly HashSet<string> _bad = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _attempts = new(StringComparer.Ordinal);

    private IStore _store;
    private ServiceProvider _services;
    private TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Gets how often the file was opened.
    /// </summary>
    public int FileOpened { get; private set; }

    public static async Task<ImportRunHarness> CreateAsync(
        IEnumerable<string> titles,
        int batchSize,
        Action<IServiceCollection> configureServices = null,
        Action<ImportFileProcessStatsPart> progress = null,
        string header = "Title",
        Action<ContentTransferEntry> configureEntry = null)
    {
        var harness = new ImportRunHarness();

        await harness.InitializeAsync(header + "\n" + string.Join('\n', titles) + "\n", batchSize, configureServices, progress, configureEntry);

        return harness;
    }

    /// <summary>
    /// Makes saving a row fail each time.
    /// </summary>
    /// <param name="titles">The titles of the rows.</param>
    public void FailAlways(params string[] titles)
        => _bad.UnionWith(titles);

    /// <summary>
    /// Makes saving a row fail the first time only.
    /// </summary>
    /// <param name="title">The title of the row.</param>
    /// <param name="exception">What it fails with.</param>
    public void FailOnce(string title, Exception exception)
        => _failOnce[title] = exception;

    /// <summary>
    /// Gets or sets what happens when a row is saved, with its title and the time it is; it may throw.
    /// </summary>
    public Action<string, int> OnSave { get; set; }

    /// <summary>
    /// Returns how often the import asked for a row to be saved, which is how often an effect outside the database of saving
    /// it happened.
    /// </summary>
    /// <param name="title">The title of the row.</param>
    public int Attempts(string title)
        => _attempts.GetValueOrDefault(title);

    /// <summary>
    /// Runs the import as the scheduled task does, until it has nothing more to do now.
    /// </summary>
    public async Task RunAsync()
    {
        await using var scope = _services.CreateAsyncScope();

        await ImportFilesBackgroundTask.ProcessEntriesAsync(scope.ServiceProvider, EntryId, TestContext.Current.CancellationToken);

        var entry = await EntryAsync();

        // Read when a test fails: why the import did what it did.
        TestContext.Current.TestOutputHelper?.WriteLine($"{entry.Status}: {System.Text.Json.JsonSerializer.Serialize(entry.GetOrCreate<ImportFileProcessStatsPart>())}");
        Assert.Null(entry.Error);
    }

    /// <summary>
    /// Runs the import until a run fails in a way that is tried again after a pause, and stops the host in the pause.
    /// </summary>
    public async Task RunUntilAFailedRunAsync()
    {
        _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var scope = _services.CreateAsyncScope();
        var run = ImportFilesBackgroundTask.ProcessEntriesAsync(scope.ServiceProvider, EntryId, stopping.Token);

        // The failure is saved before the import says that it pauses. An import that ends without a pause fails the test below.
        await Task.WhenAny(run, _paused.Task);
        Assert.True(_paused.Task.IsCompleted, "The import ended without a failed run.");
        await stopping.CancelAsync();

        try
        {
            await run;
        }
        catch (OperationCanceledException)
        {
            // Stopped in the pause.
        }
    }

    /// <summary>
    /// Records a row that stopped a run, as the watchdog does when it gives up on the run.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="batch">The rows of the batch the run was working on.</param>
    /// <param name="isWholeBatch">Whether the run was working on all of them together.</param>
    public Task StopRunOnRowAsync(int row, ImportRowRange batch, bool isWholeBatch = false)
        => ImportFilesBackgroundTask.RecordStalledRowAsync(_services, EntryId, row, batch, isWholeBatch, NullLogger.Instance, TestContext.Current.CancellationToken);

    /// <summary>
    /// Runs something on the site the import runs on, such as an action of its admin pages.
    /// </summary>
    /// <param name="run">What to run, with the services of a request.</param>
    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> run)
    {
        await using var scope = _services.CreateAsyncScope();

        return await run(scope.ServiceProvider);
    }

    public async Task<ContentTransferEntry> EntryAsync()
    {
        await using var session = _store.CreateSession();

        return await session.Query<ContentTransferEntry, ContentTransferEntryIndex>(index => index.EntryId == EntryId).FirstOrDefaultAsync(TestContext.Current.CancellationToken);
    }

    public async Task<ImportFileProcessStatsPart> ProgressAsync()
        => (await EntryAsync()).GetOrCreate<ImportFileProcessStatsPart>();

    /// <summary>
    /// Returns the titles of the items that were saved, in order.
    /// </summary>
    public async Task<string[]> SavedAsync()
        => [.. (await ItemsAsync()).Select(item => item.DisplayText)];

    /// <summary>
    /// Returns the items that were saved, in the order of their titles.
    /// </summary>
    public async Task<ContentItem[]> ItemsAsync()
    {
        await using var session = _store.CreateSession();

        return [.. (await session.Query<ContentItem>().ListAsync(TestContext.Current.CancellationToken)).OrderBy(item => item.DisplayText, StringComparer.Ordinal)];
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    private async Task InitializeAsync(string csv, int batchSize, Action<IServiceCollection> configureServices, Action<ImportFileProcessStatsPart> progress, Action<ContentTransferEntry> configureEntry)
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new ContentTransferEntryIndexProvider()]);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);

            await new ContentTransferMigrations(_store, NullLogger<ContentTransferMigrations>.Instance) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var entry = new ContentTransferEntry
            {
                EntryId = EntryId,
                ContentType = ContentType,
                Direction = ContentTransferDirection.Import,
                Status = ContentTransferEntryStatus.New,
                StoredFileName = "import.csv",
                UploadedFileName = "import.csv",
                Owner = "uploader",
                CreatedUtc = DateTime.UtcNow,
            };

            // Drafts, so the uploader needs no permission to publish.
            entry.Put(new ImportContentOptionsPart { PublishImportedContent = false });

            if (progress is not null)
            {
                var part = entry.GetOrCreate<ImportFileProcessStatsPart>();

                progress(part);
                entry.Put(part);
            }

            configureEntry?.Invoke(entry);

            await session.SaveAsync(entry, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var services = new ServiceCollection();

        services.AddLogging(logging => logging.AddProvider(new TestOutputLoggerProvider(this)));
        services.AddSingleton<IDistributedLock>(new LocalLock(NullLogger<LocalLock>.Instance));
        services.AddSingleton<IClock, Clock>();
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton(CreateFileStore(csv));
        services.AddSingleton(CreateDefinitions());
        services.AddSingleton(Mock.Of<IContentTransferImportTargetResolver>());
        services.AddSingleton<IContentTransferFileFormatProvider, CsvContentTransferFileFormatProvider>();
        services.AddScoped(_ => _store.CreateSession());
        services.AddScoped(CreateContentManager);
        services.AddScoped<IContentImportManager, TitleImportManager>();
        services.Configure<ContentImportOptions>(options =>
        {
            options.ImportBatchSize = batchSize;
            options.RequireEditPermissionPerItem = false;
        });

        // Batches run back to back: the pause between them is for a busy database.
        services.Configure<BackgroundWorkPacingOptions>(options => options.DatabaseShare = 1);
        configureServices?.Invoke(services);

        _services = services.BuildServiceProvider();
    }

    private IContentTransferFileStore CreateFileStore(string csv)
    {
        var files = new Mock<IContentTransferFileStore>();

        files.Setup(store => store.GetFileInfoAsync(It.IsAny<string>())).ReturnsAsync(Mock.Of<IFileStoreEntry>(file => file.Length == csv.Length && file.Path == "import.csv"));
        files.Setup(store => store.GetFileStreamAsync(It.IsAny<IFileStoreEntry>())).ReturnsAsync(() =>
        {
            FileOpened++;

            return new MemoryStream(Encoding.UTF8.GetBytes(csv));
        });

        return files.Object;
    }

    private static IContentDefinitionManager CreateDefinitions()
    {
        var definitions = new Mock<IContentDefinitionManager>();

        definitions.Setup(manager => manager.GetTypeDefinitionAsync(ContentType)).ReturnsAsync(new ContentTypeDefinition(ContentType, ContentType));

        return definitions.Object;
    }

    private IContentManager CreateContentManager(IServiceProvider services)
    {
        var session = services.GetRequiredService<ISession>();
        var manager = new Mock<IContentManager>();

        manager.Setup(m => m.NewAsync(ContentType)).ReturnsAsync(() => new ContentItem { ContentType = ContentType });
        manager.Setup(m => m.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(() => new ContentValidateResult());
        manager.Setup(m => m.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .Returns(async (IEnumerable<string> ids, VersionOptions _) => (await session.Query<ContentItem>().ListAsync()).Where(item => item.ContentItemId is { } id && ids.Contains(id)));
        manager.Setup(m => m.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>())).Returns((ContentItem item, VersionOptions _) => SaveAsync(item));
        manager.Setup(m => m.UpdateAsync(It.IsAny<ContentItem>())).Returns((ContentItem item) => SaveAsync(item));

        return manager.Object;

        async Task<bool> SaveAsync(ContentItem item)
        {
            var title = item.DisplayText;

            _attempts[title] = _attempts.GetValueOrDefault(title) + 1;
            OnSave?.Invoke(title, _attempts[title]);

            if (_bad.Contains(title))
            {
                throw new InvalidOperationException($"'{title}' can't be saved.");
            }

            if (_failOnce.Remove(title, out var exception))
            {
                throw exception;
            }

            await session.SaveAsync(item);

            // As a handler that reads the database does, which writes what the session holds.
            await session.FlushAsync();

            return true;
        }
    }

    private sealed class TestOutputLoggerProvider : ILoggerProvider, ILogger
    {
        private readonly ImportRunHarness _harness;

        public TestOutputLoggerProvider(ImportRunHarness harness)
        {
            _harness = harness;
        }

        public ILogger CreateLogger(string categoryName)
            => this;

        public IDisposable BeginScope<TState>(TState state)
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"{logLevel}: {formatter(state, exception)} {exception}");

            if (eventId.Name == "ImportRetrying")
            {
                _harness._paused.TrySetResult();
            }
        }

        public void Dispose()
        {
        }
    }

    private sealed class TitleImportManager : IContentImportManager
    {
        private readonly IEnumerable<IRowMapped> _mapped;

        public TitleImportManager(IEnumerable<IRowMapped> mapped)
        {
            _mapped = mapped;
        }

        public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(ImportContentContext context)
            => Task.FromResult<IReadOnlyCollection<ImportColumn>>([]);

        public Task ImportAsync(ContentImportContext context)
        {
            context.ContentItem.DisplayText = context.Row["Title"].ToString();

            if (context.Columns.Contains(nameof(ContentItem.ContentItemId)) && context.Row[nameof(ContentItem.ContentItemId)].ToString() is { Length: > 0 } id)
            {
                context.ContentItem.ContentItemId = id;
            }

            foreach (var mapped in _mapped)
            {
                mapped.Mapped(context);
            }

            return Task.CompletedTask;
        }

        public Task ExportAsync(ContentExportContext context)
            => Task.CompletedTask;

        public Task PrepareExportBatchAsync(ContentExportBatchContext context)
            => Task.CompletedTask;
    }

    /// <summary>
    /// An import handler of the scope, told of each row it maps.
    /// </summary>
    public interface IRowMapped
    {
        void Mapped(ContentImportContext context);
    }
}
