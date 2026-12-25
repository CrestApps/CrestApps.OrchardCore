using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Core.Migrations;

/// <summary>
/// A <see cref="NewFeatureDependenciesMigration"/> that reads its features from <typeparamref name="TDependencies"/>, for
/// a module whose assembly must not define data migrations (Commerce, which owns no schema). Register
/// <c>AddDataMigration&lt;NewFeatureDependenciesMigration&lt;TDependencies&gt;&gt;()</c> in the startup of the feature whose
/// dependencies grew; each <typeparamref name="TDependencies"/> makes a migration of its own.
/// </summary>
/// <typeparam name="TDependencies">The list of the features the feature came to depend on.</typeparam>
public sealed class NewFeatureDependenciesMigration<TDependencies> : NewFeatureDependenciesMigration
    where TDependencies : INewFeatureDependencies, new()
{
    private static readonly TDependencies _dependencies = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="NewFeatureDependenciesMigration{TDependencies}"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    public NewFeatureDependenciesMigration(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
        : base(shellSettings, shellFeaturesManager)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> FeatureIds
        => _dependencies.FeatureIds;

    /// <inheritdoc/>
    protected override string JobName
        => "enable-dependencies-" + typeof(TDependencies).FullName;
}
