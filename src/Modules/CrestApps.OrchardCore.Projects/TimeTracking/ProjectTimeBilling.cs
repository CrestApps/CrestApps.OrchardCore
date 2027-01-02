using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Bills time logged on a project task that no agreement pays for to the project's account.
/// </summary>
internal sealed class ProjectTimeEntryPartyResolver : ITimeEntryPartyResolver
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;

    public ProjectTimeEntryPartyResolver(ProjectTaskStore tasks, ProjectStore projects)
    {
        _tasks = tasks;
        _projects = projects;
    }

    public async Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default)
        => await ProjectTimeEntries.FindProjectAsync(entry, _tasks, _projects, cancellationToken) is { AccountId.Length: > 0 } project
            ? new RecordRef(PartyKinds.Account, project.AccountId)
            : default;
}

/// <summary>
/// Time on a fixed-price project is paid for by its price, time on a non-billable project by nobody, and time on a
/// project of no account has no customer: none of it is billed, whatever its stage and whether or not an agreement
/// covers the account.
/// </summary>
internal sealed class ProjectTimeBillingRule : ITimeEntryBillingRule
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;

    public ProjectTimeBillingRule(ProjectTaskStore tasks, ProjectStore projects)
    {
        _tasks = tasks;
        _projects = projects;
    }

    public async Task<bool> IsBillableAsync(TimeEntry entry, CancellationToken cancellationToken = default)
        => await ProjectTimeEntries.FindProjectAsync(entry, _tasks, _projects, cancellationToken) is not { } project
            || (project.BillingMethod is not (ProjectBillingMethod.FixedPrice or ProjectBillingMethod.NonBillable)
                && (!string.IsNullOrEmpty(project.AccountId) || !string.IsNullOrEmpty(project.AgreementId)));
}
