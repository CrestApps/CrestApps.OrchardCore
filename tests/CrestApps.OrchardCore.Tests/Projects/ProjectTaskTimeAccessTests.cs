using System.Security.Claims;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Controllers;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Who logs time on a project task, and in which stage: a person of the project who may track their own time, in a stage
/// people choose for themselves, whatever a form posts.
/// </summary>
public sealed class ProjectTaskTimeAccessTests
{
    private readonly Mock<ITimeTrackerService> _time = new();

    public ProjectTaskTimeAccessTests()
    {
        _time.Setup(service => service.AddAsync(It.IsAny<TimeEntry>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeTrackerResult.Fail("Stopped by the test."));
    }

    [Theory]
    [InlineData("manager", true)]
    [InlineData("member", true)]
    [InlineData("assignee", true)]
    [InlineData("viewer", false)]
    [InlineData(null, false)]
    public async Task OnlyThePeopleOfTheProject_LogTime(string userId, bool allowed)
    {
        // Arrange: everyone sees every project, as an executive does.
        await using var world = await WorldAsync();
        var user = userId is null ? new ClaimsPrincipal(new ClaimsIdentity()) : User(userId);

        // Act & Assert
        Assert.Equal(allowed, await CanLogAsync(world, user, Project()));
    }

    [Fact]
    public async Task WithoutTheRightToTrackTime_NobodyDoes()
    {
        // Arrange
        await using var world = await WorldAsync();

        // Act & Assert
        Assert.False(await CanLogAsync(world, ProjectsKit.User("manager", ProjectsPermissions.ViewAllProjects), Project()));
    }

    [Fact]
    public async Task AnAssigneeWhoCantSeeTheProject_DoesNot()
    {
        // Arrange
        await using var world = await WorldAsync();

        // Act & Assert
        Assert.False(await CanLogAsync(world, ProjectsKit.User("assignee", TimeTrackerPermissions.TrackOwnTime, ProjectsPermissions.ViewOwnProjects), Project()));
    }

    [Theory]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Cancelled)]
    public async Task OnAProjectThatEnded_NobodyDoes(ProjectStatus status)
    {
        // Arrange
        await using var world = await WorldAsync();
        var project = Project();
        project.Status = status;

        // Act & Assert
        Assert.False(await CanLogAsync(world, User("manager"), project));
    }

    [Fact]
    public async Task WhileTimeTrackerIsOff_NobodyDoes()
    {
        // Arrange
        await using var world = await WorldAsync();

        // Act
        var allowed = await world.RunAsync(services => new ProjectTimeAccess(Access(services), Authorization(services), []).CanLogAsync(User("manager"), Project(), Task(), TestContext.Current.CancellationToken));

        // Assert
        Assert.False(allowed);
    }

    [Theory]
    [InlineData("viewer", "stage-self", null)]
    [InlineData("member", "stage-self", true)]
    [InlineData("member", "stage-managers", false)]
    [InlineData("member", "stage-off", false)]
    [InlineData("member", "unknown", false)]
    [InlineData("member", null, false)]
    public async Task APostedForm_IsCheckedAgain(string userId, string stageId, bool? reachesTheTracker)
    {
        // Arrange
        await using var world = await WorldAsync();

        // Act
        var (result, errors) = await PostAsync(world, User(userId), stageId);

        // Assert
        Assert.Equal(reachesTheTracker is null, result is ForbidResult);
        Assert.Equal(reachesTheTracker == false, errors.Contains(nameof(ProjectTaskTimeViewModel.StageId)));
        _time.Verify(service => service.AddAsync(It.Is<TimeEntry>(entry => entry.UserId == userId && entry.StageId == stageId), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), reachesTheTracker == true ? Times.Once() : Times.Never());
    }

    private async Task<(IActionResult Result, IReadOnlyList<string> Errors)> PostAsync(CalendarTestHarness world, ClaimsPrincipal user, string stageId)
        => await world.RunAsync(async services =>
        {
            var projects = new Mock<IProjectService>();
            var tasks = new Mock<IProjectTaskService>();
            var html = new Mock<IHtmlLocalizer<ProjectTaskTimeController>>();
            var request = new ServiceCollection()
                .AddSingleton(_time.Object)
                .AddSingleton(Stages())
                .AddSingleton(new ProjectTimeAccess(Access(services), Authorization(services), [Stages()]))
                .BuildServiceProvider();

            projects.Setup(service => service.FindAsync("project-1", It.IsAny<CancellationToken>())).ReturnsAsync(Project());
            tasks.Setup(service => service.FindAsync("task-1", It.IsAny<CancellationToken>())).ReturnsAsync(Task());
            html.Setup(localizer => localizer[It.IsAny<string>()]).Returns((string text) => new LocalizedHtmlString(text, text));

            var clock = new Mock<ILocalClock>();
            clock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == "UTC"));

            var controller = new ProjectTaskTimeController(projects.Object, tasks.Object, clock.Object, Mock.Of<INotifier>(), html.Object)
            {
                TempData = Mock.Of<ITempDataDictionary>(),
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user, RequestServices = request } },
            };

            var result = await controller.LogTimePost("task-1", new ProjectTaskTimeViewModel { Date = new DateOnly(2026, 11, 13), StartTime = new TimeOnly(9, 0), Hours = 1, StageId = stageId });

            return (result, (IReadOnlyList<string>)[.. controller.ModelState.Where(entry => entry.Value.Errors.Count > 0).Select(entry => entry.Key)]);
        });

    private static Task<CalendarTestHarness> WorldAsync()
        => CalendarTestHarness.CreateAsync();

    private static Task<bool> CanLogAsync(CalendarTestHarness world, ClaimsPrincipal user, Project project)
        => world.RunAsync(services => new ProjectTimeAccess(Access(services), Authorization(services), [Stages()]).CanLogAsync(user, project, Task(), TestContext.Current.CancellationToken));

    private static DefaultProjectAccessService Access(IServiceProvider services)
        => new(Authorization(services), projects: null);

    private static Microsoft.AspNetCore.Authorization.IAuthorizationService Authorization(IServiceProvider services)
        => services.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationService>();

    private static ITimeStageManager Stages()
    {
        var stages = new Mock<ITimeStageManager>();
        TimeStage[] all =
        [
            new() { ItemId = "stage-self", Name = "Remote support" },
            new() { ItemId = "stage-managers", Name = "Adjustment", SelfService = false },
            new() { ItemId = "stage-off", Name = "Old", Enabled = false },
        ];

        stages.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => all.FirstOrDefault(stage => stage.ItemId == id));
        stages.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(all);

        return stages.Object;
    }

    private static ClaimsPrincipal User(string userId)
        => ProjectsKit.User(userId, TimeTrackerPermissions.TrackOwnTime, ProjectsPermissions.ViewAllProjects);

    private static Project Project()
        => new() { ItemId = "project-1", Number = "PRJ-1", Name = "Office move", Status = ProjectStatus.Active, ManagerUserId = "manager", Team = [new ProjectMember { UserId = "member" }] };

    private static ProjectTask Task()
        => new() { ItemId = "task-1", ProjectId = "project-1", Number = "T-1", Title = "Pack", AssigneeUserId = "assignee" };
}
