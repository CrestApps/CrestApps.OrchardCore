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
/// Takes the backups that were asked for, one after the other, beside everything else this server does. A large site takes
/// long, and neither a page nor the other background work of the tenant waits for it.
/// </summary>
public sealed class SiteBackupWorker
{
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly SiteBackupWorkFolders _workFolders;
    private readonly ILogger _logger;
    private int _isRunning;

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
            Start();

            return Task.CompletedTask;
        });

    private void Start()
    {
        if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
        {
            return;
        }

        // The scope that starts it ends at once, and its context must not follow the work.
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(RunAsync);
        }
    }

    private async Task RunAsync()
    {
        try
        {
            _workFolders.Purge();

            await AfterResponseWork.RunAsync(
                _shellHost,
                _shellSettings,
                scope => DeferredWork.RunAsync("site_backups", traceParent: null, scope, WorkAsync),
                _logger);
        }
        finally
        {
            Interlocked.Exchange(ref _isRunning, 0);
        }
    }

    private async Task WorkAsync(ShellScope scope)
    {
        var runner = scope.ServiceProvider.GetRequiredService<LeasedWorkRunner<SiteBackup>>();

        // One that fails is due again later, so this ends.
        while (await runner.RunDueAsync(_lifetime.ApplicationStopping) is { Done: > 0 } or { Failed: > 0 } && !_lifetime.ApplicationStopping.IsCancellationRequested)
        {
        }
    }
}
