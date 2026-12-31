using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Whom a pay run pays.
/// </summary>
public static class PayRunPeople
{
    /// <summary>
    /// Picks the profiles a run pays: the people it names, or every active profile on its pay schedule, contractors alone
    /// for a run of contractors.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="profiles">The employer's pay profiles.</param>
    /// <returns>The profiles.</returns>
    public static IReadOnlyList<EmployeePayProfile> Of(PayRun run, IEnumerable<EmployeePayProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(profiles);

        return run.StaffMemberIds.Count > 0
            ? [.. profiles.Where(profile => run.StaffMemberIds.Contains(profile.StaffMemberId))]
            : [.. profiles.Where(profile => profile.PayScheduleId == run.PayScheduleId && profile.Status == PayProfileStatus.Active
                && (run.Type != PayRunType.Contractor || profile.WorkerType == PayWorkerType.Contractor))];
    }
}
