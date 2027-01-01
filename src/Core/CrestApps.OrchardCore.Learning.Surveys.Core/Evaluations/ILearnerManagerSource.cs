namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Knows who a learner reports to. A feature that keeps such records registers one; without any, the rules that ask the
/// manager ask nobody.
/// </summary>
public interface ILearnerManagerSource
{
    /// <summary>
    /// Finds the user who manages a learner today.
    /// </summary>
    /// <param name="learnerId">The learner's user id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The manager's user id, or <see langword="null"/> when the learner has no manager who can be asked.</returns>
    Task<string> FindManagerIdAsync(string learnerId, CancellationToken cancellationToken = default);
}
