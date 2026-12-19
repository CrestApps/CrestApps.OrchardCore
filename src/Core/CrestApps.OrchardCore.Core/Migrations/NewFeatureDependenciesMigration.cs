using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Core.Migrations;

/// <summary>
/// The data migration of a feature that came to depend on other features: on a site that had the feature on before, it
/// turns them on through <see cref="NewFeatureDependencies"/>, and it is recorded once they are all on. Register a
/// subclass with <c>AddDataMigration</c> in the startup of the feature whose dependencies grew, and list in
/// <see cref="FeatureIds"/> only the dependencies added after the feature was released.
/// </summary>
public abstract class NewFeatureDependenciesMigration : DataMigration
{
    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewFeatureDependenciesMigration"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    protected NewFeatureDependenciesMigration(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
    }

    /// <summary>
    /// Gets the ids of the features the feature came to depend on.
    /// </summary>
    public abstract IReadOnlyList<string> FeatureIds { get; }

    /// <summary>
    /// Gets the name of the background job that turns them on, unique to the migration.
    /// </summary>
    protected virtual string JobName
        => "enable-dependencies-" + GetType().FullName;

    /// <summary>
    /// Turns on the features the site still has off.
    /// </summary>
    /// <returns>1 when they are all on, so the migration is recorded; 0 to run again at the next start.</returns>
    public async Task<int> CreateAsync()
        => await NewFeatureDependencies.EnableAsync(_shellSettings, _shellFeaturesManager, JobName, [.. FeatureIds]) ? 1 : 0;
}
