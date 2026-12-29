using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.TimeTracking;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// A project or a task that another module's records point to, such as time logged on it that nobody approved yet, isn't
/// deleted: the time would have no project to be billed as.
/// </summary>
public sealed class ProjectUsageTests
{
    private readonly List<TimeEntry> _entries = [];

    [Theory]
    [InlineData(TimeEntryApprovalState.Open)]
    [InlineData(TimeEntryApprovalState.Submitted)]
    [InlineData(TimeEntryApprovalState.Approved)]
    public async Task TaskWithLoggedTime_CantBeDeleted(TimeEntryApprovalState state)
    {
        // Arrange
        await using var kit = await KitAsync();
        var project = await kit.AddProjectAsync();
        var worked = (await kit.AddTaskAsync(project.ItemId, "Worked", 480)).Value;
        var untouched = (await kit.AddTaskAsync(project.ItemId, "Untouched", 480)).Value;
        _entries.Add(Entry(ProjectTime.SourceRefOf(worked.ItemId), state));

        // Act
        var refused = await DeleteTaskAsync(kit, worked.ItemId);
        var deleted = await DeleteTaskAsync(kit, untouched.ItemId);

        // Assert
        var error = Assert.Single(refused);
        Assert.Contains("Time is logged on it.", error, StringComparison.Ordinal);
        Assert.Contains("Cancel it instead.", error, StringComparison.Ordinal);
        Assert.Empty(deleted);
        Assert.Equal(["Worked"], await TasksAsync(kit, project.ItemId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProjectWithLoggedTime_CantBeDeleted(bool onATask)
    {
        // Arrange: deleting a project deletes its tasks too.
        await using var kit = await KitAsync();
        var project = await kit.AddProjectAsync();
        var task = (await kit.AddTaskAsync(project.ItemId, "Worked", 480)).Value;
        var entry = Entry(onATask ? ProjectTime.SourceRefOf(task.ItemId) : ProjectTime.SourceRefOfProject(project.ItemId), TimeEntryApprovalState.Open);
        _entries.Add(entry);

        // Act
        var refused = await DeleteAsync();
        var left = await TasksAsync(kit, project.ItemId);
        _entries.Clear();
        var deleted = await DeleteAsync();

        // Assert
        Assert.Contains("Time is logged on it.", Assert.Single(refused), StringComparison.Ordinal);
        Assert.Equal(["Worked"], left);
        Assert.Empty(deleted);

        Task<IReadOnlyList<string>> DeleteAsync()
            => kit.RunAsync(services => services.GetRequiredService<IProjectService>().DeleteAsync(project.ItemId, TestContext.Current.CancellationToken));
    }

    private Task<ProjectsKit> KitAsync()
    {
        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntryQuery query, CancellationToken _) => [.. _entries.Where(entry => entry.Source == query.Source && entry.SourceRef == query.SourceRef)]);

        return ProjectsKit.CreateAsync(services => services.AddSingleton<IProjectUsage>(new ProjectTimeUsage(tracker.Object, RecipeRoundTrip.Localizer<ProjectTimeUsage>())));
    }

    private static TimeEntry Entry(string sourceRef, TimeEntryApprovalState state)
        => new() { ItemId = "entry-1", UserId = "user-9", Source = ProjectsConstants.TimeSource, SourceRef = sourceRef, ApprovalState = state };

    private static Task<IReadOnlyList<string>> DeleteTaskAsync(ProjectsKit kit, string taskId)
        => kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().DeleteAsync(taskId, TestContext.Current.CancellationToken));

    private static async Task<IEnumerable<string>> TasksAsync(ProjectsKit kit, string projectId)
        => (await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().ListAsync(projectId, TestContext.Current.CancellationToken))).Select(task => task.Title);
}
