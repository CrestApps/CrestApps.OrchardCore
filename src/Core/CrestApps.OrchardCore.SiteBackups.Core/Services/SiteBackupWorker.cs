using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Takes the backups and does the restores that were asked for, beside everything else this server does. A large site takes
/// long, and neither a page nor the other background work of the tenant waits for it. Backups are taken one after the
/// other, and so are restores, and a restore doesn't wait for the backups of other sites.
/// </summary>
public sealed class SiteBackupWorker
{
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly SiteBackupWorkFolders _workFolders;
    private readonly ILogger _logger;
    private readonly Work _backups = new("site_backups", DrainAsync<SiteBackup>);
    private readonly Work _restores = new("site_restores", DrainAsync<SiteRestore>);

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupWorker"/> class.
    /// </summary>
    /// <param name="shellHost">Makes the scope of the work.</param>
    /// <param name="shellSettings">The tenant.</param>
    /// <param name="lifetime">Says when the application stops.</param>
    /// <param name="workFolders">The working folders.</param>
    /// <param name="logger">The logger.</param>
    public SiteBackupWorker(
        IShellHost shellHost,
        ShellSettings shellSettings,
        IHostApplicationLifetime lifetime,
        SiteBackupWorkFolders workFolders,
        ILogger<SiteBackupWorker> logger)
    {
        _shellHost = shellHost;
        _shellSettings = shellSettings;
        _lifetime = lifetime;
        _workFolders = workFolders;
        _logger = logger;
    }

    /// <summary>
    /// Begins once what the current scope saved is stored. It does nothing when this server is at it already, as the work
    /// goes on until nothing is left.
    /// </summary>
    public void StartAfterScope()
        => ShellScope.AddDeferredTask(_ =>
        {
            Start(_backups);
            Start(_restores);

            return Task.CompletedTask;
        });

    private void Start(Work work)
    {
        lock (work)
        {
            if (work.Running is { IsCompleted: false })
            {
                return;
            }

            // The scope that starts it ends at once, and its context must not follow the work.
            using (ExecutionContext.SuppressFlow())
            {
                work.Running = Task.Run(() => RunAsync(work));
            }
        }
    }

    // It logs what fails, and what it leaves is due again later.
    private Task RunAsync(Work work)
        => AfterResponseWork.RunAsync(
            _shellHost,
            _shellSettings,
            scope =>
            {
                _workFolders.Purge();

                return DeferredWork.RunAsync(work.Name, traceParent: null, scope, shellScope => work.DrainAsync(shellScope, _lifetime.ApplicationStopping));
            },
            _logger);

    private static async Task DrainAsync<T>(ShellScope scope, CancellationToken stopping)
        where T : CatalogItem, ILeasedWorkItem
    {
        var runner = scope.ServiceProvider.GetRequiredService<LeasedWorkRunner<T>>();

        // One that fails is due again later, so this ends.
        while (await runner.RunDueAsync(stopping) is { Done: > 0 } or { Failed: > 0 } && !stopping.IsCancellationRequested)
        {
        }
    }

    private sealed class Work(string name, Func<ShellScope, CancellationToken, Task> drainAsync)
    {
        public Task Running { get; set; }

        public string Name { get; } = name;

        public Func<ShellScope, CancellationToken, Task> DrainAsync { get; } = drainAsync;
    }
}
