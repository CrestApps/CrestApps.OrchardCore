using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Tells whether a module's records point to a project or to one of its tasks, such as time logged on it. One in use
/// can't be deleted: it is cancelled instead, so the records keep what they point to. Register one with
/// <c>services.AddProjectUsage&lt;T&gt;()</c>.
/// </summary>
public interface IProjectUsage
{
    /// <summary>
    /// Returns why the record is in use, such as "Time is logged on it.", or <see langword="null"/> when no record of the
    /// module points to it.
    /// </summary>
    /// <param name="record">The project or the task: its kind is <see cref="ProjectsConstants.RecordKinds.Project"/> or
    /// <see cref="ProjectsConstants.RecordKinds.ProjectTask"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    Task<string> GetUsageAsync(RecordRef record, CancellationToken cancellationToken = default);
}
