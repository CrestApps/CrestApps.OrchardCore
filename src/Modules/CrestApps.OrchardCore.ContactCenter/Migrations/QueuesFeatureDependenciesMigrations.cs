using CrestApps.OrchardCore.Core.Migrations;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ContactCenter.Migrations;

/// <summary>
/// Turns on, on a site that had Queues on before, the features it came to depend on: Resources, whose repeater the queue editor uses.
/// </summary>
internal sealed class QueuesFeatureDependenciesMigrations : NewFeatureDependenciesMigration
{
    private static readonly string[] _featureIds =
    [
        ResourcesConstants.Feature.Area,
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="QueuesFeatureDependenciesMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    public QueuesFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
        : base(shellSettings, shellFeaturesManager)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> FeatureIds
        => _featureIds;
}
