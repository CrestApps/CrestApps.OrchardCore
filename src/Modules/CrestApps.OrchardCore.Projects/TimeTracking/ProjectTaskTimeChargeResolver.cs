using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Charges time logged on a project task when it is logged (plan M09, M11 J): to the project's agreement when it has
/// one, else to the agreement of the project's account that covers the work on its day, so a later change of the
/// project's agreement only moves the time logged after it. Time of an internal project counts against nothing.
/// </summary>
internal sealed class ProjectTaskTimeChargeResolver : ITimeEntryChargeResolver
{
    private readonly ProjectTaskStore _tasks;
    private readonly ProjectStore _projects;
    private readonly IAgreementCoverageService _coverage;

    public ProjectTaskTimeChargeResolver(ProjectTaskStore tasks, ProjectStore projects, IAgreementCoverageService coverage)
    {
        _tasks = tasks;
        _projects = projects;
        _coverage = coverage;
    }

    public async Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal)
            || ProjectTime.TaskIdOf(entry.SourceRef) is not { } taskId
            || await _tasks.FindByIdAsync(taskId, cancellationToken) is not { } task
            || await _projects.FindByIdAsync(task.ProjectId, cancellationToken) is not { } project)
        {
            return default;
        }

        if (!string.IsNullOrEmpty(project.AgreementId))
        {
            return new RecordRef(AgreementsConstants.RecordKind, project.AgreementId);
        }

        if (string.IsNullOrEmpty(project.AccountId))
        {
            return default;
        }

        var decision = await _coverage.ResolveAsync(new CoverageRequest
        {
            AccountId = project.AccountId,
            WorkStartUtc = entry.StartUtc,
            WorkDate = DateOnly.FromDateTime(entry.StartUtc),
            Subject = new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId),
            WorkRoleId = entry.WorkRoleId ?? task.WorkRoleId,
            TimeStageId = entry.StageId,
        }, cancellationToken);

        return string.IsNullOrEmpty(decision?.AgreementId) ? default : new RecordRef(AgreementsConstants.RecordKind, decision.AgreementId);
    }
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
