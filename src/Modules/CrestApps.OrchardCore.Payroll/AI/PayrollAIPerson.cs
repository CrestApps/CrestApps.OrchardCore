using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Staff.Models;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Someone an employer pays.
/// </summary>
/// <param name="Profile">Their pay profile.</param>
/// <param name="Staff">Their staff member, or <see langword="null"/> when it no longer exists.</param>
internal sealed record PayrollAIPerson(EmployeePayProfile Profile, StaffMember Staff)
{
    /// <summary>
    /// Gets what they are called.
    /// </summary>
    public string Name => Staff?.DisplayName ?? Profile.LegalName ?? Profile.StaffMemberId;
}
