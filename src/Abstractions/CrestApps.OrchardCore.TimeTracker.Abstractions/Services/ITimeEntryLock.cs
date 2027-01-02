namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says when a person's time in a span may not change, such as when its period is submitted or approved. The time
/// tracker asks every lock before it adds, inserts, changes or removes time kept here.
/// </summary>
public interface ITimeEntryLock
{
    /// <summary>
    /// Finds why a person's time in a span may not change.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="startUtc">The start of the span, in UTC.</param>
    /// <param name="endUtc">The end of the span, in UTC.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, for the person who tried, or <see langword="null"/> when it may change.</returns>
    Task<string> FindLockAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default);
}
