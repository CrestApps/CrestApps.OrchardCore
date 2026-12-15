using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.TimeTracking;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Projects;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// The per-entry check of the time tracker (<see cref="ITimeEntryValidator"/>): every way time is kept (added, inserted,
/// started by a switch, edited) asks the validators first, and a refusal keeps nothing; Projects uses it to refuse
/// time on the tasks of a closed or cancelled project from My Week, the timesheet and the API too.
/// </summary>
public sealed class TimeEntryValidatorTests
{
    private const string Refused = "task-closed";

    [Fact]
    public async Task AddInsertAndSwitch_AskTheValidators_AndARefusalKeepsNothing()
    {
        // Arrange
        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddTimeEntryValidator<RefusingValidator>());
        var start = kit.Now.AddHours(-3);

        // Act
        var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(Entry(kit, start), "ana", null, TestContext.Current.CancellationToken));
        var inserted = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().InsertAsync(Entry(kit, start), "ana", null, TestContext.Current.CancellationToken));
        var switched = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SwitchAsync(TimeApprovalKit.UserId, "Ana", kit.Billable.ItemId, ProjectsConstants.TimeSource, "ana", Refused, TestContext.Current.CancellationToken));
        var allowed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(Entry(kit, start, "task-open"), "ana", null, TestContext.Current.CancellationToken));
        var edited = await kit.Harness.RunAsync(async services =>
        {
            var time = services.GetRequiredService<ITimeTrackerService>();
            var entry = await time.FindAsync(allowed.Entry.ItemId, TestContext.Current.CancellationToken);

            RefusingValidator.RefuseEverything = true;

            try
            {
                return await time.UpdateAsync(entry.ItemId, entry.StageId, entry.StartUtc, entry.EndUtc.Value.AddMinutes(-30), "shorter", "ana", "Correction.", TestContext.Current.CancellationToken);
            }
            finally
            {
                RefusingValidator.RefuseEverything = false;
            }
        });
        var kept = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [TimeApprovalKit.UserId] }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal([RefusingValidator.Reason], added.Errors);
        Assert.Equal([RefusingValidator.Reason], inserted.Errors);
        Assert.Equal([RefusingValidator.Reason], switched.Errors);
        Assert.True(allowed.Succeeded, string.Join(" ", allowed.Errors));
        Assert.Equal([RefusingValidator.Reason], edited.Errors);
        Assert.Equal([allowed.Entry.ItemId], kept.Select(entry => entry.ItemId));
        Assert.Equal(allowed.Entry.EndUtc, kept[0].EndUtc);
    }

    [Fact]
    public async Task ClosedProjectValidator_RefusesTimeOnTheTasksOfClosedAndCancelledProjects()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var open = await kit.AddProjectAsync();
        var cancelled = await kit.AddProjectAsync(project => project.Name = "Retired");
        var closed = await kit.AddProjectAsync(project => project.Name = "Finished");
        var openTask = (await kit.AddTaskAsync(open.ItemId, "Build", 480)).Value;
        var cancelledTask = (await kit.AddTaskAsync(cancelled.ItemId, "Build", 480)).Value;
        var closedTask = (await kit.AddTaskAsync(closed.ItemId, "Build", 480)).Value;

        await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(closedTask.ItemId, ProjectTaskStatus.Completed, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(cancelled.ItemId, ProjectStatus.Cancelled, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(closed.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(closed.ItemId, ProjectStatus.Completed, "pm", TestContext.Current.CancellationToken));
        var closing = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CloseAsync(closed.ItemId, null, "pm", TestContext.Current.CancellationToken));

        Assert.True(closing.Succeeded, string.Join(" ", closing.Errors));

        // Act
        var reasons = await kit.RunAsync(async services =>
        {
            var validator = ActivatorUtilities.CreateInstance<ClosedProjectTimeEntryValidator>(services, RecipeRoundTrip.Localizer<ClosedProjectTimeEntryValidator>());

            return new[]
            {
                await validator.ValidateAsync(TaskEntry(openTask.ItemId), TestContext.Current.CancellationToken),
                await validator.ValidateAsync(TaskEntry(cancelledTask.ItemId), TestContext.Current.CancellationToken),
                await validator.ValidateAsync(TaskEntry(closedTask.ItemId), TestContext.Current.CancellationToken),
                await validator.ValidateAsync(new TimeEntry { Source = "Ticket", SourceRef = ProjectTime.SourceRefOf(closedTask.ItemId) }, TestContext.Current.CancellationToken),
            };
        });

        // Assert
        Assert.Null(reasons[0]);
        Assert.Contains("Retired", reasons[1]);
        Assert.Contains("cancelled", reasons[1]);
        Assert.Contains("Finished", reasons[2]);
        Assert.Contains("closed", reasons[2]);
        Assert.Null(reasons[3]);
    }

    [Fact]
    public void ProjectsTimeTrackerStartup_RegistersTheClosedProjectValidator()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new global::CrestApps.OrchardCore.Projects.TimeTracking.TimeTrackerStartup().ConfigureServices(services);

        // Assert
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ITimeEntryValidator) && descriptor.ImplementationType == typeof(ClosedProjectTimeEntryValidator));
    }

    private static TimeEntry Entry(TimeApprovalKit kit, DateTime start, string taskId = Refused)
        => new()
        {
            UserId = TimeApprovalKit.UserId,
            UserName = "Ana",
            StageId = kit.Billable.ItemId,
            StartUtc = start,
            EndUtc = start.AddHours(1),
            Source = ProjectsConstants.TimeSource,
            SourceRef = taskId,
        };

    private static TimeEntry TaskEntry(string taskId)
        => new()
        {
            UserId = "tech",
            Source = ProjectsConstants.TimeSource,
            SourceRef = ProjectTime.SourceRefOf(taskId),
            StartUtc = new DateTime(2026, 11, 16, 15, 0, 0, DateTimeKind.Utc),
        };

    private sealed class RefusingValidator : ITimeEntryValidator
    {
        public const string Reason = "That task takes no more time.";

        public static bool RefuseEverything { get; set; }

        public Task<string> ValidateAsync(TimeEntry entry, CancellationToken cancellationToken = default)
            => Task.FromResult(RefuseEverything || entry.SourceRef == Refused ? Reason : null);
    }
}
