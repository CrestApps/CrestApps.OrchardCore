namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Lists the work roles a time entry can be done as, for the entry editor; the module that owns work roles registers
/// it. Without one, entries have no work role field.
/// </summary>
public interface ITimeEntryWorkRoles
{
    /// <summary>
    /// Lists the work roles.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The work roles, by name.</returns>
    Task<IReadOnlyList<TimeEntryWorkRole>> ListAsync(CancellationToken cancellationToken = default);
}
