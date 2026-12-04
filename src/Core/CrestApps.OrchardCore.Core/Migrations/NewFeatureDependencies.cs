using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundJobs;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Core.Migrations;

/// <summary>
/// Turns on the features a feature came to depend on, for a site that had it on before.
/// </summary>
/// <remarks>
/// Orchard Core loads a new dependency of an enabled feature, but doesn't record it as enabled, so the feature list
/// doesn't show it and it goes away when the site's features change later. A data migration of the feature calls
/// <see cref="EnableAsync"/> and returns its version only when nothing is left to do: migrations that run while a tenant
/// starts run no deferred tasks, so the features are turned on after the request ends, and the migration runs again at
/// the next start until they are on.
/// </remarks>
public static class NewFeatureDependencies
{
    /// <summary>
    /// Returns the ids among <paramref name="featureIds"/> that an existing site still has off. A new site, which turns
    /// the whole chain on while it is set up, has none.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    /// <param name="featureIds">The features the feature depends on now.</param>
    /// <returns>The ids of the features to turn on.</returns>
    public static async Task<IReadOnlyList<string>> MissingAsync(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager, params string[] featureIds)
    {
        ArgumentNullException.ThrowIfNull(shellSettings);
        ArgumentNullException.ThrowIfNull(shellFeaturesManager);

        if (shellSettings.IsInitializing() || featureIds is not { Length: > 0 })
        {
            return [];
        }

        var enabled = (await shellFeaturesManager.GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);

        return [.. featureIds.Where(id => !enabled.Contains(id)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Turns on, after the request ends, the features among <paramref name="featureIds"/> the site still has off.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    /// <param name="jobName">The name of the background job, unique to the calling migration.</param>
    /// <param name="featureIds">The features the feature depends on now.</param>
    /// <returns><see langword="true"/> when they are all on already, so the migration can be recorded.</returns>
    public static async Task<bool> EnableAsync(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager, string jobName, params string[] featureIds)
    {
        ArgumentException.ThrowIfNullOrEmpty(jobName);

        var missing = await MissingAsync(shellSettings, shellFeaturesManager, featureIds);

        if (missing.Count == 0)
        {
            return true;
        }

        await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(jobName, async scope =>
        {
            var manager = scope.ServiceProvider.GetRequiredService<IShellFeaturesManager>();
            var enabled = (await manager.GetEnabledFeaturesAsync()).Select(feature => feature.Id).ToHashSet(StringComparer.Ordinal);
            var features = (await manager.GetAvailableFeaturesAsync())
                .Where(feature => missing.Contains(feature.Id) && !enabled.Contains(feature.Id))
                .ToArray<IFeatureInfo>();

            if (features.Length > 0)
            {
                // Without force, a feature is refused when any feature in its dependency chain is still off.
                await manager.EnableFeaturesAsync(features, force: true);
            }
        });

        return false;
    }
}
