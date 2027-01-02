using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// Keeps a restored child tenant from working by itself. It runs last, so it replaces the settings of the background tasks
/// the child tenant has.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Child)]
public sealed class RestoredChildStartup : StartupBase
{
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestoredChildStartup"/> class.
    /// </summary>
    /// <param name="shellSettings">The settings of the child tenant.</param>
    public RestoredChildStartup(ShellSettings shellSettings)
    {
        _shellSettings = shellSettings;
    }

    /// <inheritdoc/>
    public override int Order => int.MaxValue;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        if (_shellSettings.GetRestorePointUtc() is not null)
        {
            services.RemoveAll<IBackgroundTaskSettingsProvider>();
            services.AddScoped<IBackgroundTaskSettingsProvider, HeldBackgroundTaskSettingsProvider>();
        }
    }
}
