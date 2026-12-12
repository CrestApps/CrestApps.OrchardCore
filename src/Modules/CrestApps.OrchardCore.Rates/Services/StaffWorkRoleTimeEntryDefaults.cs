using CrestApps.Core;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// Gives new time the work role its person bills as, the default role on their staff record, when the record the time
/// is logged on names none.
/// </summary>
internal sealed class StaffWorkRoleTimeEntryDefaults : ITimeEntryDefaultsProvider
{
    private readonly IStaffMemberManager _staff;

    public StaffWorkRoleTimeEntryDefaults(IStaffMemberManager staff)
    {
        _staff = staff;
    }

    public int Order => TimeEntryDefaultsOrder.Person;

    public async Task<TimeEntryDefaults> GetDefaultsAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (string.IsNullOrEmpty(entry.UserId)
            || await _staff.FindByUserIdAsync(entry.UserId, cancellationToken) is not { } staff
            || !staff.TryGet<StaffWorkRole>(out var role)
            || string.IsNullOrEmpty(role.DefaultWorkRoleId))
        {
            return null;
        }

        return new TimeEntryDefaults { WorkRoleId = role.DefaultWorkRoleId };
    }
}

/// <summary>
/// Lists the work roles for the time entry editor.
/// </summary>
internal sealed class TimeEntryWorkRoles : ITimeEntryWorkRoles
{
    private readonly WorkRoleStore _workRoles;

    public TimeEntryWorkRoles(WorkRoleStore workRoles)
    {
        _workRoles = workRoles;
    }

    public async Task<IReadOnlyList<TimeEntryWorkRole>> ListAsync(CancellationToken cancellationToken = default)
        => [.. (await _workRoles.ListAsync(activeOnly: false, cancellationToken))
            .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(role => new TimeEntryWorkRole(role.ItemId, role.Name, role.Active))];
}
