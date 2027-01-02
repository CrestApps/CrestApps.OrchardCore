using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Tells whether a site that was sold runs, whether it is a tenant of the Default tenant or a child tenant.
/// </summary>
public sealed class SoldSiteStates
{
    private readonly SoldChildTenants _children;
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldSiteStates"/> class.
    /// </summary>
    /// <param name="children">The sites a parent tenant sold.</param>
    /// <param name="shellHost">The tenants, for the sites the Default tenant sold.</param>
    /// <param name="shellSettings">The settings of this tenant.</param>
    public SoldSiteStates(
        SoldChildTenants children,
        IShellHost shellHost,
        ShellSettings shellSettings)
    {
        _children = children;
        _shellHost = shellHost;
        _shellSettings = shellSettings;
    }

    /// <summary>
    /// Returns whether the site a job created runs.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> IsRunningAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (_children.IsAvailable)
        {
            return await _children.FindAsync(job, cancellationToken) is { State: ChildTenantRuntimeState.Running };
        }

        return _shellSettings.IsDefaultShell() && _shellHost.TryGetSettings(job.TenantName, out var settings) && settings.IsRunning();
    }

    /// <summary>
    /// Returns whether the site a job created was suspended since.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> IsSuspendedAsync(TenantProvisioningJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Status != TenantProvisioningStatus.Succeeded)
        {
            return false;
        }

        if (_children.IsAvailable)
        {
            return await _children.FindAsync(job, cancellationToken) is { State: ChildTenantRuntimeState.Suspended };
        }

        return _shellSettings.IsDefaultShell() && _shellHost.TryGetSettings(job.TenantName, out var settings) && settings.IsDisabled();
    }
}
