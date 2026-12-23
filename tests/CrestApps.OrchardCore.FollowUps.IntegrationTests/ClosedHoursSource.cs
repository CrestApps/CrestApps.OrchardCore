using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// A business hours schedule that never opens.
/// </summary>
public sealed class ClosedHoursSource : IHoursScheduleSource
{
    /// <summary>
    /// The id of the schedule.
    /// </summary>
    public const string ScheduleId = "always-closed";

    /// <inheritdoc/>
    public Task<HoursSchedule> FindAsync(string scheduleId, CancellationToken cancellationToken = default)
        => Task.FromResult(scheduleId == ScheduleId ? new HoursSchedule() : null);

    /// <inheritdoc/>
    public Task<IReadOnlyList<HoursScheduleOption>> ListAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<HoursScheduleOption>>([new HoursScheduleOption(ScheduleId, "Always closed")]);
}
