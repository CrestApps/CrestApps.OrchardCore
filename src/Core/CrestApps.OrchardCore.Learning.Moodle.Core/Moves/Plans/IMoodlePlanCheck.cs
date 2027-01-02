namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;

/// <summary>
/// Compares a move with the plan of this site. It is there only on sites that can have a plan.
/// </summary>
public interface IMoodlePlanCheck
{
    /// <summary>
    /// Counts what the move needs, from what its dry run found.
    /// </summary>
    /// <param name="context">The dry run, which looked at every record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A need for every kind of limit the move can touch.</returns>
    Task<IReadOnlyList<MoodleNeed>> CountAsync(MoodleCarryContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Compares what a dry run found with what the plan allows now, so a larger plan shows at once.
    /// </summary>
    /// <param name="work">The dry run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A line for every limit the plan has, none for a site without a plan.</returns>
    Task<IReadOnlyList<MoodlePlanRoom>> CompareAsync(MoodleRun work, CancellationToken cancellationToken = default);
}
