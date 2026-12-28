using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Core;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Projects on a real SQLite store: its indexes, handlers, scheduler and commands, with the clock at Monday 16 November
/// 2026, noon in New York, and the site's calendar (Monday to Friday, 09:00 to 17:00 in New York).
/// </summary>
internal sealed class ProjectsKit : IAsyncDisposable
{
    public CalendarTestHarness Harness { get; private set; }

    /// <summary>
    /// Gets the observer that records what the commands told.
    /// </summary>
    public RecordingProjectObserver Observer { get; } = new();

    public static async Task<ProjectsKit> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var kit = new ProjectsKit();

        kit.Harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddProjectsCore();
                services.AddOpenHours();
                services.RemoveAll<INumberSequence>();
                services.AddSingleton<INumberSequence, InMemoryNumberSequence>();
                services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
                services.AddSingleton<global::OrchardCore.Modules.ILocalClock>(new FixedOffsetLocalClock(() => CalendarTestHarness.Now, TimeSpan.FromHours(-5)));
                services.AddSingleton<IProjectObserver>(kit.Observer);
                configure?.Invoke(services);
            },
            ProjectsIndexSchema.CreateAsync,
            [new ProjectIndexProvider(), new ProjectMemberIndexProvider(), new ProjectTaskIndexProvider(), new ProjectTypeIndexProvider(), new ProjectTemplateIndexProvider(), new ChangeOrderIndexProvider()],
            [ProjectsConstants.CollectionName]);

        return kit;
    }

    /// <summary>
    /// Creates a project starting Monday 7 December 2026, checking it; its errors fail the test.
    /// </summary>
    public Task<Project> AddProjectAsync(Action<Project> configure = null)
        => Harness.RunAsync(async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync();

            project.Name = "Migration";
            project.StartDate = new DateOnly(2026, 12, 7);
            project.Currency = "USD";
            configure?.Invoke(project);

            var result = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Value;
        });

    /// <summary>
    /// Adds a task to a project through the task service.
    /// </summary>
    public Task<ProjectResult<ProjectTask>> AddTaskAsync(string projectId, string title, int minutes, Action<ProjectTask> configure = null)
        => Harness.RunAsync(async services =>
        {
            var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync();

            task.ProjectId = projectId;
            task.Title = title;
            task.DurationMinutes = minutes;
            task.EstimateMinutes = minutes;
            configure?.Invoke(task);

            return await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, TestContext.Current.CancellationToken);
        });

    /// <summary>
    /// Runs work with the services of one unit of work, which is saved after.
    /// </summary>
    public Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
        => Harness.RunAsync(work);

    /// <summary>
    /// A signed-in user with permissions.
    /// </summary>
    public static ClaimsPrincipal User(string userId, params global::OrchardCore.Security.Permissions.Permission[] permissions)
        => CalendarTestHarness.User(userId, [.. permissions.Select(permission => permission.Name)]);

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();
}

/// <summary>
/// Records what project observers are told.
/// </summary>
internal sealed class RecordingProjectObserver : IProjectObserver
{
    public List<string> Events { get; } = [];

    public Task OnCreatedAsync(Project project, CancellationToken cancellationToken = default)
        => Add($"created:{project.Number}");

    public Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
        => Add($"status:{previous}->{project.Status}");

    public Task OnClosedAsync(Project project, CancellationToken cancellationToken = default)
        => Add("closed");

    public Task OnTaskStatusChangedAsync(Project project, ProjectTask task, ProjectTaskStatus previous, CancellationToken cancellationToken = default)
        => Add($"task:{task.Title}:{previous}->{task.Status}");

    public Task OnMilestoneAchievedAsync(Project project, ProjectTask milestone, CancellationToken cancellationToken = default)
        => Add($"milestone:{milestone.Title}");

    public Task OnBudgetThresholdReachedAsync(Project project, int percent, ProjectBudgetSummary summary, CancellationToken cancellationToken = default)
        => Add($"threshold:{percent}");

    public Task OnBaselineCapturedAsync(Project project, ProjectBaseline baseline, CancellationToken cancellationToken = default)
        => Add($"baseline:{baseline.Name}");

    public Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
        => Add($"change:{changeOrder.Status}");

    private Task Add(string text)
    {
        lock (Events)
        {
            Events.Add(text);
        }

        return Task.CompletedTask;
    }
}
