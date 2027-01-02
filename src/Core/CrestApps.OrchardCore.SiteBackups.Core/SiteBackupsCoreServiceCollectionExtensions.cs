using CrestApps.OrchardCore.SiteBackups.Core.Encryption;
using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.SiteBackups.Core.Providers;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.SiteBackups.Core;

/// <summary>
/// Registers the Site Backups services.
/// </summary>
public static class SiteBackupsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the service, its store in a folder, and the providers of SQLite and PostgreSQL. The module that uses it adds
    /// <see cref="ISiteBackupSubjects"/> and <see cref="ISiteRestoreTarget"/>, and binds <see cref="SiteBackupsOptions"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddSiteBackupsCoreServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(SiteBackupsConstants.CollectionName));
        services.AddSingleton<IIndexProvider, SiteBackupIndexProvider>();
        services.AddLeasedWorkQueue<SiteBackup>(options =>
        {
            options.CollectionName = SiteBackupsConstants.CollectionName;
            options.MaxAttempts = SiteBackupHandler.MaxAttempts;
        });
        services.AddLeasedWorkRunner<SiteBackup, SiteBackupHandler>(options =>
        {
            options.Backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(5), TimeSpan.FromHours(1));
            options.WaitDelay = TimeSpan.FromMinutes(5);
        });
        services.AddOptions<LeasedWorkRunnerOptions<SiteBackup>>().Configure<IOptions<SiteBackupsOptions>>((runner, options) => runner.Lease = options.Value.Lease);

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(SiteBackupsConstants.RestoreCollectionName));
        services.AddSingleton<IIndexProvider, SiteRestoreIndexProvider>();
        services.AddLeasedWorkQueue<SiteRestore>(options =>
        {
            options.CollectionName = SiteBackupsConstants.RestoreCollectionName;
            options.MaxAttempts = SiteRestoreHandler.MaxAttempts;
        });
        services.AddLeasedWorkRunner<SiteRestore, SiteRestoreHandler>(options =>
        {
            options.Backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10));
            options.WaitDelay = TimeSpan.FromSeconds(30);
        });
        services.AddOptions<LeasedWorkRunnerOptions<SiteRestore>>().Configure<IOptions<SiteBackupsOptions>>((runner, options) => runner.Lease = options.Value.Lease);

        services.AddSingleton<SiteBackupCipher>();
        services.AddSingleton<PostgreSqlTools>();
        services.AddSingleton<SiteBackupWorkFolders>();
        services.AddSingleton<SiteBackupWorker>();
        services.TryAddSingleton<ISiteBackupStore, FolderSiteBackupStore>();
        services.AddSiteBackupProvider<SqliteSiteBackupProvider>();
        services.AddSiteBackupProvider<PostgreSqlSiteBackupProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISiteMomentProvider, PostgreSqlMomentProvider>());
        services.AddScoped<SiteBackupReader>();
        services.AddScoped<SiteBackupWriter>();
        services.AddScoped<SiteBackupRecords>();
        services.AddScoped<SiteBackupPruner>();
        services.AddScoped<ISiteBackupService, SiteBackupService>();
        services.AddScoped<SiteRestoreRecords>();
        services.AddScoped<SiteRestorer>();
        services.AddScoped<ISiteRestoreService, SiteRestoreService>();

        return services;
    }

    /// <summary>
    /// Adds what backs up one kind of database. The one added last for a kind is used.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddSiteBackupProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, ISiteBackupProvider
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISiteBackupProvider, TProvider>());

        return services;
    }
}
