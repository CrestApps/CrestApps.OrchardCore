using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// A host whose parent tenant backs up its child tenants to a folder.
/// </summary>
internal sealed class SiteBackupsHost : IAsyncDisposable
{
    public const string Parent = "seller";

    private static readonly TimeSpan _patience = TimeSpan.FromMinutes(2);

    private readonly string _folder;

    private SiteBackupsHost(TenantHierarchyTestHost host, string folder)
    {
        Host = host;
        _folder = folder;
    }

    public TenantHierarchyTestHost Host { get; }

    public string StoreFolder => Path.Combine(_folder, "store");

    public string Password { get; } = $"Th-{Guid.NewGuid():N}!aA1";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Starts the host.
    /// </summary>
    /// <param name="postgreSql">The connection string of a PostgreSQL server for the child tenants, or <see langword="null"/> for SQLite.</param>
    /// <param name="strategy">How the child tenants share that server.</param>
    /// <returns>The host.</returns>
    public static async Task<SiteBackupsHost> StartAsync(string postgreSql = null, ChildDatabaseStrategy strategy = ChildDatabaseStrategy.DatabasePerChild)
    {
        var folder = Directory.CreateTempSubdirectory("crestapps-site-backups-").FullName;
        var configuration = new Dictionary<string, string>
        {
            ["OrchardCore:CrestApps:SiteBackups:Folder"] = Path.Combine(folder, "store"),
            ["OrchardCore:CrestApps:SiteBackups:WorkFolder"] = Path.Combine(folder, "work"),
            ["OrchardCore:CrestApps:SiteBackups:EncryptionKey"] = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=",
        };

        if (postgreSql is not null)
        {
            configuration["TenantHierarchy:DatabasePools:pg:DatabaseProvider"] = SiteBackupsConstants.DatabaseProviders.PostgreSql;
            configuration["TenantHierarchy:DatabasePools:pg:ConnectionString"] = postgreSql;
            configuration["TenantHierarchy:DatabasePools:pg:RetainRemovedDatabases"] = "false";
        }

        var started = new SiteBackupsHost(await TenantHierarchyTestHost.StartAsync(configuration), folder);
        var host = started.Host;
        await host.SetupTenantAsync(ShellSettings.DefaultShellName, "Blank", "platform", started.Password);
        await started.EnableAsync(ShellSettings.DefaultShellName, TenantHierarchyConstants.Features.Platform);
        await host.CreateTenantAsync(Parent, $"{Parent}.localhost");
        await host.SetupTenantAsync(Parent, "Blank", "owner", started.Password);
        await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var (result, errors) = await services.GetRequiredService<TenantHierarchyPlatformService>().MakeParentAsync(Parent, Parent, "Seller", new ParentTenantPolicy
            {
                MaxChildren = 20,
                DatabaseStrategy = postgreSql is null ? default : strategy,
                DatabasePool = postgreSql is null ? null : "pg",
            });

            Assert.True(result.Succeeded, $"{result.Error} {string.Join(' ', errors.Values)}");
        });
        await started.EnableAsync(Parent, SiteBackupsConstants.Features.SiteBackups);

        return started;
    }

    /// <summary>
    /// Turns a feature on in a tenant.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="featureId">The feature.</param>
    /// <returns>A task.</returns>
    public Task EnableAsync(string tenant, string featureId)
        => Host.InTenantAsync(tenant, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var feature = (await features.GetAvailableFeaturesAsync()).Single(feature => feature.Id == featureId);
            await features.EnableFeaturesAsync([feature], force: true);
        });

    /// <summary>
    /// Creates a child tenant and sets it up.
    /// </summary>
    /// <param name="slug">Its name in addresses.</param>
    /// <returns>The child tenant.</returns>
    public async Task<ChildTenantEntry> CreateSiteAsync(string slug)
    {
        var entry = await Host.InTenantAsync(Parent, async services =>
        {
            var (result, created) = await services.GetRequiredService<ChildTenantManager>().CreateAsync(new CreateChildTenantRequest
            {
                DisplayName = $"Site {slug}",
                Slug = slug,
                RecipeName = "Blank",
            });
            Assert.True(result.Succeeded, result.Error);

            return created;
        });
        await Host.InTenantAsync(Parent, async services =>
        {
            var result = await services.GetRequiredService<ChildTenantManager>().SetupAsync(entry.EntryId);
            Assert.True(result.Succeeded, result.Error);
        });

        return await Host.InTenantAsync(Parent, services => services.GetRequiredService<ChildTenantEntryStore>().FindByEntryIdAsync(entry.EntryId));
    }

    /// <summary>
    /// Backs up a child tenant and waits for the end.
    /// </summary>
    /// <param name="siteId">The child tenant.</param>
    /// <returns>The backup.</returns>
    public async Task<SiteBackup> BackUpAsync(string siteId)
    {
        var requested = await Host.InTenantAsync(Parent, async services =>
        {
            var backup = await services.GetRequiredService<ISiteBackupService>().RequestAsync(siteId, SiteBackupReason.Requested, "owner", Token);
            services.GetRequiredService<SiteBackupWorker>().StartAfterScope();

            return backup;
        });
        Assert.NotNull(requested);

        for (var started = DateTime.UtcNow; DateTime.UtcNow - started < _patience; await Task.Delay(200, Token))
        {
            var backup = await Host.InTenantAsync(Parent, services => services.GetRequiredService<ISiteBackupService>().FindAsync(requested.ItemId, Token));

            if (!backup.IsOpen || backup.Error is not null)
            {
                Assert.True(backup.IsComplete, $"The backup failed: {backup.Error} {backup.LastError}");

                return backup;
            }
        }

        Assert.Fail("The backup didn't end.");

        return null;
    }

    /// <summary>
    /// Restores a child tenant and waits for the end.
    /// </summary>
    /// <param name="request">What to restore.</param>
    /// <returns>The restore.</returns>
    public async Task<SiteRestore> RestoreAsync(SiteRestoreRequest request)
    {
        var requested = await Host.InTenantAsync(Parent, async services =>
        {
            var restore = await services.GetRequiredService<ISiteRestoreService>().RequestAsync(request, Token);
            services.GetRequiredService<SiteBackupWorker>().StartAfterScope();

            return restore;
        });
        Assert.NotNull(requested);

        for (var started = DateTime.UtcNow; DateTime.UtcNow - started < _patience; await Task.Delay(200, Token))
        {
            var restore = await Host.InTenantAsync(Parent, async services =>
            {
                var service = services.GetRequiredService<ISiteRestoreService>();
                var state = await service.GetStateAsync(request.SiteId, Token);

                return state.Open ?? (request.Kind == SiteRestoreKind.Drill ? await service.FindNewestDrillAsync(Token) : state.Newest);
            });

            if (!restore.IsOpen || restore.Error is not null)
            {
                return restore;
            }
        }

        Assert.Fail("The restore didn't end.");

        return null;
    }

    /// <summary>
    /// Gets what is left to do for a child tenant after a restore.
    /// </summary>
    /// <param name="siteId">The child tenant.</param>
    /// <returns>The state.</returns>
    public Task<SiteRestoreTargetState> GetStateAsync(string siteId)
        => Host.InTenantAsync(Parent, services => services.GetRequiredService<ISiteRestoreTarget>().GetStateAsync(siteId, Token));

    /// <summary>
    /// Gives a tenant another name, which is stored in its database.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="name">The name.</param>
    /// <returns>A task that ends when it is saved.</returns>
    public Task RenameAsync(string tenant, string name)
        => Host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.SiteName = name;
            await siteService.UpdateSiteSettingsAsync(site);
        });

    /// <summary>
    /// Reads the name of a tenant from its database.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The name.</returns>
    public Task<string> GetNameAsync(string tenant)
        => Host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).SiteName);

    /// <summary>
    /// Gets whether the background tasks of a tenant run.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns><see langword="true"/> when at least one does.</returns>
    public Task<bool> WorksByItselfAsync(string tenant)
        => Host.InTenantAsync(tenant, async services =>
        {
            var settings = services.GetService<IBackgroundTaskSettingsProvider>();

            foreach (var task in services.GetServices<IBackgroundTask>())
            {
                if (settings is null || (await settings.GetSettingsAsync(task)).Enable)
                {
                    return true;
                }
            }

            return false;
        });

    /// <summary>
    /// Protects a value with the keys of a tenant, like a module protects a password in its settings.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="value">The value.</param>
    /// <returns>What is stored.</returns>
    public Task<string> ProtectAsync(string tenant, string value)
        => Host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Test").Protect(value)));

    /// <summary>
    /// Reads what a backup holds.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <returns>The manifest.</returns>
    public Task<SiteBackupManifest> ReadAsync(SiteBackup backup)
        => Host.InTenantAsync(Parent, services => services.GetRequiredService<SiteBackupReader>().ReadManifestAsync(backup.SiteId, backup.ItemId, Token));

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();

        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
