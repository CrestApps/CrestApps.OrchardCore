namespace CrestApps.OrchardCore.Core.Migrations;

/// <summary>
/// The features a feature came to depend on after it was released, for <see cref="NewFeatureDependenciesMigration{TDependencies}"/>.
/// A module whose assembly must not define data migrations of its own lists them in a class of this kind.
/// </summary>
public interface INewFeatureDependencies
{
    /// <summary>
    /// Gets the ids of the features the feature came to depend on.
    /// </summary>
    IReadOnlyList<string> FeatureIds { get; }
}
