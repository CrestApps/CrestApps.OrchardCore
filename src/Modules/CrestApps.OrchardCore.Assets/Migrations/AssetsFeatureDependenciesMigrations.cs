using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Core.Migrations;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Assets.Migrations;

/// <summary>
/// Turns on, on a site that had Assets on before, the features it came to depend on: Addresses, which an asset's location uses.
/// </summary>
internal sealed class AssetsFeatureDependenciesMigrations : NewFeatureDependenciesMigration
{
    private static readonly string[] _featureIds =
    [
        AddressConstants.Feature.ModuleId,
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetsFeatureDependenciesMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    public AssetsFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
        : base(shellSettings, shellFeaturesManager)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> FeatureIds
        => _featureIds;
}
