using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Migrations;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Learning.Assessments;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// A site with a SQLite database and files, and a parent that backs it up to a folder.
/// </summary>
internal sealed class SiteBackupTestSite : IAsyncDisposable
{
    public const string SiteId = "4sitebackupsite0000000000a";
    public const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    public const string OtherKey = "/wECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    private readonly string _root = Directory.CreateTempSubdirectory("crestapps-site-backups-").FullName;
    private readonly Mock<ISiteBackupSubjects> _subjects = new();
    private readonly Mock<ISiteService> _siteService = new();
    private IStore _store;

    private SiteBackupTestSite()
    {
    }

    public TestClock Clock { get; } = new() { UtcNow = new DateTime(2027, 1, 20, 3, 0, 0, DateTimeKind.Utc) };

    public SiteBackupsOptions Options { get; } = new() { EncryptionKey = Key };

    public SiteBackupSubject Subject { get; set; } = new(SiteId, "Harbor Training", null, null);

    public ServiceProvider Services { get; private set; }

    public string SiteFolder => Path.Combine(_root, "site");

    public string WorkFolder => Path.Combine(_root, "work");

    public string DatabaseFile => Path.Combine(SiteFolder, "yessql.db");

    public SiteBackupSource Source => new()
    {
        SiteId = SiteId,
        Name = "Harbor Training",
        TenantName = "harbor",
        Folder = SiteFolder,
        Database = new SiteDatabase { Provider = SiteBackupsConstants.DatabaseProviders.Sqlite, ConnectionString = $"Data Source={DatabaseFile}" },
    };

    public static async Task<SiteBackupTestSite> CreateAsync(Action<SiteBackupsOptions> configure = null, Action<IServiceCollection> configureServices = null)
    {
        var site = new SiteBackupTestSite();
        Directory.CreateDirectory(site.SiteFolder);
        site.Options.Folder = Path.Combine(site._root, "store");
        site.Options.WorkFolder = site.WorkFolder;
        configure?.Invoke(site.Options);
        await site.StartAsync(configureServices);

        return site;
    }

    public void WriteFile(string path, string content)
    {
        var file = Path.Combine(SiteFolder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, content);
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={DatabaseFile};Pooling=False");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public Task<SiteBackupResult> WriteAsync(string backupId = "4backup000000000000000000a")
        => RunAsync<SiteBackupWriter, SiteBackupResult>(writer => writer.WriteAsync(Source, backupId, TestContext.Current.CancellationToken));

    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> run)
    {
        await using var scope = Services.CreateAsyncScope();
        var result = await run(scope.ServiceProvider.GetRequiredService<TService>());
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    public Task<(int Done, int Failed)> WorkAsync()
        => RunAsync<LeasedWorkRunner<SiteBackup>, (int, int)>(runner => runner.RunDueAsync(TestContext.Current.CancellationToken));

    public string[] ListStore(string folder)
    {
        var path = Path.Combine(Options.Folder, "sites", SiteId, folder);

        return Directory.Exists(path) ? [.. Directory.GetFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)] : [];
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        _store.Dispose();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private async Task StartAsync(Action<IServiceCollection> configureServices)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={Path.Combine(_root, "parent.db")};Pooling=False"));
        _store.RegisterIndexes([new SiteBackupIndexProvider(), new LeasedWorkItemIndexProvider<SiteBackup>(SiteBackupsConstants.CollectionName)], SiteBackupsConstants.CollectionName);
        _store.RegisterIndexes([new SiteRestoreIndexProvider(), new LeasedWorkItemIndexProvider<SiteRestore>(SiteBackupsConstants.RestoreCollectionName)], SiteBackupsConstants.RestoreCollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(SiteBackupsConstants.CollectionName, cancellationToken);
        await _store.InitializeCollectionAsync(SiteBackupsConstants.RestoreCollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await new SiteBackupsMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        _subjects.Setup(subjects => subjects.FindAsync(SiteId, It.IsAny<CancellationToken>())).ReturnsAsync(() => Subject);
        _subjects.Setup(subjects => subjects.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => Subject is null ? [] : [Subject]);
        _subjects.Setup(subjects => subjects.GetSourceAsync(SiteId, It.IsAny<CancellationToken>())).ReturnsAsync(() => Subject is null ? null : Source);
        _siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSiteBackupsCoreServices();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(Options));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(new ShellOptions { ShellsApplicationDataPath = _root }));
        services.AddSingleton(new ShellSettings { Name = "Default" });
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton<IDistributedLock, KeyedDistributedLock>();
        services.AddSingleton(Mock.Of<IHostApplicationLifetime>());
        services.AddSingleton(_siteService.Object);
        services.AddSingleton(_subjects.Object);
        services.AddSingleton(_store);
        services.AddScoped(_ => _store.CreateSession());
        configureServices?.Invoke(services);
        Services = services.BuildServiceProvider();
    }
}
