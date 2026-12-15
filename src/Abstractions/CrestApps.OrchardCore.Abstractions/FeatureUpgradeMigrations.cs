using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundJobs;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore;

/// <summary>
/// Turns a feature on from a data migration when a site is upgraded, so something the site used keeps working after it
/// moved behind that feature. A site being set up is left alone: it chooses its features itself.
/// </summary>
public static class FeatureUpgradeMigrations
{
    /// <summary>
    /// Turns the feature on after the current request ends. Call it from a migration's <c>CreateAsync</c> and return
    /// its result: 1 records the migration (the site is being set up, or the feature is already on), 0 leaves it
    /// unrecorded, so it runs again at the next start until the feature is on.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    /// <param name="featureId">The id of the feature to turn on.</param>
    /// <returns>The version to record for the migration.</returns>
    public static async Task<int> EnableFeatureAsync(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager, string featureId)
    {
        if (!await NeedsEnablingAsync(shellSettings, shellFeaturesManager, featureId))
        {
            return 1;
        }

        // Migrations that run while a tenant starts run no deferred tasks, so the feature is enabled after the request
        // ends instead.
        await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync($"enable-{featureId}", async scope =>
        {
            var featuresManager = scope.ServiceProvider.GetRequiredService<IShellFeaturesManager>();

            if (await IsEnabledAsync(featuresManager, featureId))
            {
                return;
            }

            var feature = (await featuresManager.GetAvailableFeaturesAsync())
                .FirstOrDefault(feature => feature.Id == featureId);

            if (feature is not null)
            {
                // Without force, the feature is refused when any feature in its dependency chain is still off.
                await featuresManager.EnableFeaturesAsync([feature], force: true);
            }
        });

        return 0;
    }

    /// <summary>
    /// Whether the feature has to be turned on: the site is not being set up and the feature is off.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    /// <param name="featureId">The id of the feature.</param>
    /// <returns><see langword="true"/> when the feature has to be turned on.</returns>
    public static async Task<bool> NeedsEnablingAsync(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager, string featureId)
    {
        ArgumentNullException.ThrowIfNull(shellSettings);
        ArgumentNullException.ThrowIfNull(shellFeaturesManager);
        ArgumentException.ThrowIfNullOrEmpty(featureId);

        return !shellSettings.IsInitializing() && !await IsEnabledAsync(shellFeaturesManager, featureId);
    }

    private static async Task<bool> IsEnabledAsync(IShellFeaturesManager shellFeaturesManager, string featureId)
        => (await shellFeaturesManager.GetEnabledFeaturesAsync()).Any(feature => feature.Id == featureId);
}
