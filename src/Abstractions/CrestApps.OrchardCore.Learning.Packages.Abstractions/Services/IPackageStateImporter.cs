using CrestApps.OrchardCore.Learning.Packages.Models;

namespace CrestApps.OrchardCore.Learning.Packages.Services;

/// <summary>
/// Writes what learners did in a learning package before: its attempts, scores and the data a learner continues from, from
/// a recipe or from another learning system. The progress of the learner doesn't change and nobody is told.
/// </summary>
public interface IPackageStateImporter
{
    /// <summary>
    /// Writes a state in the current session. An enrollment has one state for each package, so a second one replaces it.
    /// </summary>
    /// <param name="state">The state. Its enrollment must belong to its learner.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stored state, or why it was refused.</returns>
    Task<PackageStateImportResult> ImportAsync(PackageRuntimeState state, CancellationToken cancellationToken = default);
}
