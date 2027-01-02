using CrestApps.OrchardCore.Learning.Programs.Models;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// Writes how far people were on a learning path in another system, with the dates of that system. Nobody is enrolled in
/// a course, nobody is told, and nothing is issued for a path completed there. Start a path through
/// <see cref="ILearningPathService"/> instead when somebody starts it now.
/// </summary>
public interface ILearningPathImporter
{
    /// <summary>
    /// Writes the progress of a person. The courses they completed and the stage they are at are worked out from their
    /// enrollments. Progress the person already has on the path is replaced.
    /// </summary>
    /// <param name="progress">The path, the person, the state, the dates and where it came from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stored progress, or <see langword="null"/> when the path is not there.</returns>
    Task<LearningPathProgress> ImportAsync(LearningPathProgress progress, CancellationToken cancellationToken = default);
}
