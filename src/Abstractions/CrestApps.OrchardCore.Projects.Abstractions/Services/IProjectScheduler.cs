using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Works out the schedule of a network of tasks: forward and backward passes over the working minutes of a calendar,
/// for finish-to-start, start-to-start, finish-to-finish and start-to-finish links with lags, pins that are kept and
/// flagged, total slack and the critical path, and phase rollups. It is pure: it reads nothing and saves nothing.
/// </summary>
public interface IProjectScheduler
{
    /// <summary>
    /// Schedules a network.
    /// </summary>
    /// <param name="network">The network.</param>
    /// <returns>The schedule, or why the network was refused.</returns>
    ScheduleResult Schedule(ScheduleNetwork network);
}
