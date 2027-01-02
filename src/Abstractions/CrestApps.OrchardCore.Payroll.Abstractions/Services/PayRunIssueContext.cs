using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// A pay run that is being calculated, for the sources of its issues (see <see cref="IPayRunIssueSource"/>).
/// </summary>
public sealed class PayRunIssueContext
{
    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    public PayRun Run { get; set; }

    /// <summary>
    /// Gets or sets the pay profiles of everyone the run pays.
    /// </summary>
    public IReadOnlyList<EmployeePayProfile> Profiles { get; set; } = [];

    /// <summary>
    /// Gets or sets what was entered on the run itself.
    /// </summary>
    public IReadOnlyList<PayRunInput> Inputs { get; set; } = [];

    /// <summary>
    /// Gets or sets the earlier runs that left hours for later (see <see cref="PayRun.LeftForLaterIds"/>).
    /// </summary>
    public IReadOnlyList<PayRun> RunsThatLeftHours { get; set; } = [];

    /// <summary>
    /// Gets or sets the staff members whose pay is calculated again, or <see langword="null"/> when everyone's is. The run
    /// keeps the issues it has of the others.
    /// </summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; }
}
