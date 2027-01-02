using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// With Time Tracker on, time not approved yet keeps a project from closing, a project or a task with time logged on it
/// isn't deleted, no time is logged on the tasks of a closed or cancelled project, and time on a project's tasks is billed
/// as the project is, to its account.
/// </summary>
[RequireFeatures(TimeTrackerConstants.Features.TimeTracker)]
public sealed class TimeTrackerStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddProjectCloseCheck<ProjectUnapprovedTimeCloseCheck>();
        services.AddProjectUsage<ProjectTimeUsage>();
        services.AddTimeEntryValidator<ClosedProjectTimeEntryValidator>();
        services.AddTimeEntryBillingRule<ProjectTimeBillingRule>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryPartyResolver, ProjectTimeEntryPartyResolver>());
        services.AddTimeEntryRecordSource(ProjectsConstants.RecordKinds.ProjectTask, ProjectsConstants.TimeSource);
        services.AddTimeEntryRecordSource(ProjectsConstants.RecordKinds.Project, ProjectsConstants.TimeSource);
        services.AddTimeEntryRecordAccess<ProjectTimeEntryRecordAccess>();
        services.AddTimeEntryDefaultsProvider<ProjectTaskTimeEntryDefaults>();
    }
}
