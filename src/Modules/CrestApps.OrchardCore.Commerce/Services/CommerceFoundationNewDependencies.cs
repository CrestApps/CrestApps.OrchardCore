using CrestApps.OrchardCore.Core.Migrations;
using CrestApps.OrchardCore.Resources;

namespace CrestApps.OrchardCore.Commerce.Services;

/// <summary>
/// The features Commerce Foundation came to depend on: Resources, which now holds the admin list filters the commerce
/// lists use. A site that had Commerce Foundation on before gets them through
/// <see cref="NewFeatureDependenciesMigration{TDependencies}"/>, since Commerce defines no data migration of its own.
/// </summary>
internal sealed class CommerceFoundationNewDependencies : INewFeatureDependencies
{
    private static readonly string[] _featureIds =
    [
        ResourcesConstants.Feature.Area,
    ];

    /// <inheritdoc/>
    public IReadOnlyList<string> FeatureIds
        => _featureIds;
}
