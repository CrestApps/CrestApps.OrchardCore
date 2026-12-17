using CrestApps.OrchardCore.Core.Migrations;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Teams.Migrations;

/// <summary>
/// Turns on, on a site that had Teams on before, the features it came to depend on: Resources, whose repeater and pickers the team editor uses.
/// </summary>
internal sealed class TeamsFeatureDependenciesMigrations : NewFeatureDependenciesMigration
{
    private static readonly string[] _featureIds =
    [
        ResourcesConstants.Feature.Area,
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamsFeatureDependenciesMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    public TeamsFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
        : base(shellSettings, shellFeaturesManager)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> FeatureIds
        => _featureIds;
}
