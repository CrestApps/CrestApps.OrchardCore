using CrestApps.OrchardCore.Core.Migrations;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Approvals.Migrations;

/// <summary>
/// Turns on, on a site that had Approvals on before, the features it came to depend on: Rate Limits, which limits the decision links e-mailed to approvers.
/// </summary>
internal sealed class ApprovalsFeatureDependenciesMigrations : NewFeatureDependenciesMigration
{
    private static readonly string[] _featureIds =
    [
        OrchardCoreFeatureIds.RateLimits,
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalsFeatureDependenciesMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    public ApprovalsFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
        : base(shellSettings, shellFeaturesManager)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> FeatureIds
        => _featureIds;
}
