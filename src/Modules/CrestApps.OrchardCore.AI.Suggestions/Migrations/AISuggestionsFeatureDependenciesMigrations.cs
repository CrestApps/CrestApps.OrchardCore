using CrestApps.OrchardCore.Core.Migrations;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Suggestions.Migrations;

/// <summary>
/// Turns on, on a site that had AI Suggestions on before, the feature it came to depend on: Rate Limits, which limits how
/// often each user may ask for a suggestion.
/// </summary>
internal sealed class AISuggestionsFeatureDependenciesMigrations : NewFeatureDependenciesMigration
{
    private static readonly string[] _featureIds =
    [
        OrchardCoreFeatureIds.RateLimits,
    ];

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionsFeatureDependenciesMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The tenant's features.</param>
    public AISuggestionsFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
        : base(shellSettings, shellFeaturesManager)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> FeatureIds
        => _featureIds;
}
