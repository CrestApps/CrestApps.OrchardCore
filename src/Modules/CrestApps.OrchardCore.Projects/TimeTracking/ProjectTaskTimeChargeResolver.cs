using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Charges time logged on a project or a task of its when it is logged (plan M09, M11 J): to the project's agreement when it has
/// one, else to the agreement of the project's account that covers the work on its day, so a later change of the
/// project's agreement only moves the time logged after it. Time of an internal project counts against nothing. An
/// agreement of another account than the project's, which a project saved before <see cref="Agreements.ProjectAgreementHandler"/>
/// may still have, is passed over: one customer's work never uses up another's hours.
/// </summary>
internal sealed class ProjectTaskTimeChargeResolver : ITimeEntryChargeResolver
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;
    private readonly IAgreementCoverageService _coverage;
    private readonly IAgreementManager _agreements;

    public ProjectTaskTimeChargeResolver(ProjectTaskStore tasks, ProjectStore projects, IAgreementCoverageService coverage, IAgreementManager agreements)
    {
        _agreements = agreements;
        _tasks = tasks;
        _projects = projects;
        _coverage = coverage;
    }

    public async Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        if (await ProjectTimeEntries.FindProjectAsync(entry, _tasks, _projects, cancellationToken) is not { } project)
        {
            return default;
        }

        if (!string.IsNullOrEmpty(project.AgreementId) && !await IsOfAnotherAccountAsync(project, cancellationToken))
        {
            return new RecordRef(AgreementsConstants.RecordKind, project.AgreementId);
        }

        if (string.IsNullOrEmpty(project.AccountId))
        {
            return default;
        }

        var task = ProjectTime.TaskIdOf(entry.SourceRef) is { } taskId ? await _tasks.FindByIdAsync(taskId, cancellationToken) : null;
        var decision = await _coverage.ResolveAsync(new CoverageRequest
        {
            AccountId = project.AccountId,
            WorkStartUtc = entry.StartUtc,
            WorkDate = DateOnly.FromDateTime(entry.StartUtc),
            Subject = task is null ? new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId) : new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId),
            WorkRoleId = entry.WorkRoleId ?? task?.WorkRoleId,
            TimeStageId = entry.StageId,
        }, cancellationToken);

        return string.IsNullOrEmpty(decision?.AgreementId) ? default : new RecordRef(AgreementsConstants.RecordKind, decision.AgreementId);
    }

    // A project without an account has nobody else's work on it, so it keeps its agreement.
    private async Task<bool> IsOfAnotherAccountAsync(Project project, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(project.AccountId)
            && await _agreements.FindByIdAsync(project.AgreementId, cancellationToken) is { } agreement
            && !string.Equals(agreement.AccountId, project.AccountId, StringComparison.Ordinal);
}

/// <summary>
/// With Agreements and Time Tracker on, time logged on project tasks is charged to the project's agreement, else to
/// the covering agreement of its account.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements, TimeTrackerConstants.Features.TimeTracker)]
public sealed class AgreementChargeStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryChargeResolver, ProjectTaskTimeChargeResolver>());
    }
}
