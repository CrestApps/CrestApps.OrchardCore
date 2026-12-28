using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The Projects core (WP09-T01): numbering, the project life cycle, tasks of closed projects, phases, closing with
/// blockers, and the scope of who sees which project.
/// </summary>
public sealed class ProjectsTests
{
    [Theory]
    [InlineData(ProjectStatus.Planning, ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.Active, ProjectStatus.OnHold, true)]
    [InlineData(ProjectStatus.OnHold, ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.Active, ProjectStatus.Completed, true)]
    [InlineData(ProjectStatus.Completed, ProjectStatus.Closed, true)]
    [InlineData(ProjectStatus.Planning, ProjectStatus.Cancelled, true)]
    [InlineData(ProjectStatus.OnHold, ProjectStatus.Cancelled, true)]
    [InlineData(ProjectStatus.Planning, ProjectStatus.Completed, false)]
    [InlineData(ProjectStatus.Planning, ProjectStatus.Closed, false)]
    [InlineData(ProjectStatus.Active, ProjectStatus.Closed, false)]
    [InlineData(ProjectStatus.Completed, ProjectStatus.Cancelled, false)]
    [InlineData(ProjectStatus.Closed, ProjectStatus.Active, false)]
    [InlineData(ProjectStatus.Cancelled, ProjectStatus.Planning, false)]
    public void Lifecycle_FollowsStateMachine(ProjectStatus from, ProjectStatus to, bool allowed)
    {
        // Act
        var canMove = ProjectLifecycle.CanMove(from, to);

        // Assert
        Assert.Equal(allowed, canMove);
    }

    [Fact]
    public async Task Create_NumbersAndStartsInPlanning()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();

        // Act
        var first = await kit.AddProjectAsync();
        var second = await kit.AddProjectAsync(project => project.Status = ProjectStatus.Active);

        // Assert
        Assert.Equal("PRJ-00001", first.Number);
        Assert.Equal("PRJ-00002", second.Number);
        Assert.Equal(ProjectStatus.Planning, second.Status);
        Assert.Contains("created:PRJ-00001", kit.Observer.Events);
    }

    [Fact]
    public async Task ChangeStatus_RefusedOffTheLifecycle_AllowedOnIt()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();

        // Act
        var skipped = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Completed, "pm", TestContext.Current.CancellationToken));
        var started = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));

        // Assert
        Assert.False(skipped.Succeeded);
        Assert.True(started.Succeeded);
        Assert.Equal(ProjectStatus.Active, started.Value.Status);
        Assert.Contains("status:Planning->Active", kit.Observer.Events);
    }

    [Fact]
    public async Task TaskInClosedProject_Refused()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();

        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Cancelled, "pm", TestContext.Current.CancellationToken));

        // Act
        var result = await kit.AddTaskAsync(project.ItemId, "Late work", 480);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(0, await kit.RunAsync(services => services.GetRequiredService<ProjectTaskStore>().CountByProjectAsync(project.ItemId, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task Task_NumberedAndScheduledOnTheProjectCalendar()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();

        // Act
        var design = await kit.AddTaskAsync(project.ItemId, "Design", 960);
        var build = await kit.AddTaskAsync(project.ItemId, "Build", 480, task => task.Dependencies = [new ProjectTaskDependency { PredecessorTaskId = design.Value.ItemId, LagMinutes = 480 }]);

        // Assert: Design takes Monday and Tuesday 7-8 December; Build waits a working day, so it runs on Thursday.
        Assert.Equal("T-00001", design.Value.Number);
        Assert.Equal(new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc), design.Value.StartUtc);
        Assert.Equal(new DateTime(2026, 12, 8, 22, 0, 0, DateTimeKind.Utc), design.Value.FinishUtc);
        Assert.Equal(new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc), build.Value.StartUtc);
        Assert.True(build.Value.Critical);
    }

    [Fact]
    public async Task Dependency_ThatMakesACycle_Refused()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var a = (await kit.AddTaskAsync(project.ItemId, "A", 480)).Value;
        var b = (await kit.AddTaskAsync(project.ItemId, "B", 480, task => task.Dependencies = [new ProjectTaskDependency { PredecessorTaskId = a.ItemId }])).Value;

        // Act
        var result = await kit.RunAsync(async services =>
        {
            var tasks = services.GetRequiredService<IProjectTaskService>();
            var first = await tasks.FindAsync(a.ItemId, TestContext.Current.CancellationToken);

            first.Dependencies = [new ProjectTaskDependency { PredecessorTaskId = b.ItemId }];

            return await tasks.UpdateAsync(first, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task Phase_CompletedWithAnOpenTask_Refused()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.Phases = [new ProjectPhase { Id = "build", Name = "Build" }]);

        await kit.AddTaskAsync(project.ItemId, "Code", 480, task => task.PhaseId = "build");

        // Act
        var validation = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<Project>>();
            var stored = await manager.FindByIdAsync(project.ItemId, TestContext.Current.CancellationToken);

            stored.Phases[0].Completed = true;

            return await manager.ValidateAsync(stored, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.False(validation.Succeeded);
    }

    [Fact]
    public async Task Phases_AtMostFifty()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();

        // Act
        var validation = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<Project>>();
            var project = await manager.NewAsync();

            project.Name = "Too many phases";
            project.Phases = [.. Enumerable.Range(1, ProjectsConstants.MaxPhases + 1).Select(number => new ProjectPhase { Id = $"p{number}", Name = $"Phase {number}" })];

            return await manager.ValidateAsync(project, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.False(validation.Succeeded);
    }

    [Fact]
    public async Task Close_WithOpenTasks_BlockedUnlessAReasonOverrides()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();

        await kit.AddTaskAsync(project.ItemId, "Unfinished", 480);
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Completed, "pm", TestContext.Current.CancellationToken));

        // Act
        var refused = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, null, "pm", TestContext.Current.CancellationToken));
        var overridden = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, "The customer dropped the last task.", "pm", TestContext.Current.CancellationToken));

        // Assert
        Assert.False(refused.Succeeded);
        Assert.True(overridden.Succeeded);
        Assert.Equal(ProjectStatus.Closed, overridden.Value.Status);
        Assert.Equal("The customer dropped the last task.", overridden.Value.CloseOverrideReason);
        Assert.Equal([ProjectsConstants.CloseBlockers.OpenTasks], overridden.Value.OverriddenBlockers);
        Assert.Contains("closed", kit.Observer.Events);
    }

    [Fact]
    public async Task Update_WithAStatus_SavesBothOrNeither_AndChecksTheMoveOnTheChangedValues()
    {
        // Arrange: a completed project; a project of the agreement agr-unbilled can't close.
        await using var kit = await ProjectsKit.CreateAsync(services => services.AddProjectCloseCheck<UnbilledAgreementCloseCheck>());
        var project = await kit.AddProjectAsync();

        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Completed, "pm", TestContext.Current.CancellationToken));
        kit.Observer.Events.Clear();

        // Act
        var refused = await CloseWithAsync("agr-unbilled");
        var stored = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken));
        var toldOfRefusal = kit.Observer.Events.ToList();
        var closed = await CloseWithAsync("agr-billed");

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Equal((nameof(Project.Status), "Work is not billed."), (refused.Field, Assert.Single(refused.Errors)));
        Assert.Equal(("Migration", null, ProjectStatus.Completed), (stored.Name, stored.AgreementId, stored.Status));
        Assert.Empty(toldOfRefusal);

        Assert.True(closed.Succeeded, string.Join(" ", closed.Errors));
        Assert.Equal(("Renamed", "agr-billed", ProjectStatus.Closed), (closed.Value.Name, closed.Value.AgreementId, closed.Value.Status));
        Assert.Equal(["status:Completed->Closed", "closed"], kit.Observer.Events);

        Task<ProjectResult<Project>> CloseWithAsync(string agreementId)
            => kit.RunAsync(services => services.GetRequiredService<IProjectService>().UpdateAsync(project.ItemId, fresh =>
            {
                fresh.Name = "Renamed";
                fresh.AgreementId = agreementId;

                return Task.CompletedTask;
            }, ProjectStatus.Closed, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Milestone_AchievedOnce_ObserversToldOnce()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var milestone = (await kit.AddTaskAsync(project.ItemId, "Sign-off", 0)).Value;

        // Act
        var first = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestone.ItemId, "pm", TestContext.Current.CancellationToken));
        var second = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestone.ItemId, "pm", TestContext.Current.CancellationToken));

        // Assert
        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.Equal(ProjectTaskStatus.Completed, second.Value.Status);
        Assert.Single(kit.Observer.Events, text => text == "milestone:Sign-off");
    }

    [Fact]
    public async Task Scope_ViewOwn_SeesOnlyProjectsTheyManageOrAreOnTheTeamOf()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var managed = await kit.AddProjectAsync(project => project.ManagerUserId = "ann");
        var member = await kit.AddProjectAsync(project => project.Team = [new ProjectMember { UserId = "ann" }]);
        var other = await kit.AddProjectAsync(project => project.ManagerUserId = "bob");
        var ann = ProjectsKit.User("ann", ProjectsPermissions.ViewOwnProjects);
        var admin = ProjectsKit.User("admin", ProjectsPermissions.ViewAllProjects);
        var stranger = ProjectsKit.User("eve");

        // Act
        var (annSees, adminSees, strangerScope, annCanSeeOther) = await kit.RunAsync(async services =>
        {
            var access = services.GetRequiredService<IProjectAccessService>();
            var projects = services.GetRequiredService<IProjectService>();
            var annScope = await access.GetScopeAsync(ann, TestContext.Current.CancellationToken);
            var adminScope = await access.GetScopeAsync(admin, TestContext.Current.CancellationToken);

            return (
                (await projects.ListAsync(annScope, new ProjectListQuery(), TestContext.Current.CancellationToken)).Projects.Select(project => project.ItemId).ToList(),
                (await projects.ListAsync(adminScope, new ProjectListQuery(), TestContext.Current.CancellationToken)).Projects.Select(project => project.ItemId).ToList(),
                await access.GetScopeAsync(stranger, TestContext.Current.CancellationToken),
                await access.CanViewAsync(ann, await projects.FindAsync(other.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        });

        // Assert
        Assert.Equal(new[] { managed.ItemId, member.ItemId }.Order(StringComparer.Ordinal), annSees.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { managed.ItemId, member.ItemId, other.ItemId }.Order(StringComparer.Ordinal), adminSees.Order(StringComparer.Ordinal));
        Assert.Null(strangerScope);
        Assert.False(annCanSeeOther);
    }

    [Fact]
    public async Task Baselines_AtMostTen()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();

        await kit.AddTaskAsync(project.ItemId, "Work", 480);

        // Act
        ProjectResult<Project> last = null;

        for (var number = 0; number <= ProjectsConstants.MaxBaselines; number++)
        {
            last = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().CaptureBaselineAsync(project.ItemId, null, "pm", TestContext.Current.CancellationToken));
        }

        var stored = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(last.Succeeded);
        Assert.Equal(ProjectsConstants.MaxBaselines, stored.Baselines.Count);
        Assert.Equal("Baseline 1", stored.Baselines[0].Name);
        Assert.Single(stored.Baselines[0].Tasks);
    }

    /// <summary>
    /// A task a recipe adds without its remaining effort has all of it to do, as one added by hand. At zero it would count
    /// as finished, and a project nobody started would show 100%.
    /// </summary>
    [Theory]
    [InlineData("NotStarted", null, 480)]
    [InlineData("InProgress", null, 480)]
    [InlineData("InProgress", 120, 120)]
    [InlineData("InProgress", 0, 0)]
    [InlineData("Completed", null, 0)]
    public async Task ARecipeTask_WithoutItsRemainingEffort_HasItsEstimateToDo(string status, int? remaining, int expected)
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var data = new JsonObject
        {
            ["ProjectId"] = project.ItemId,
            ["Title"] = "Order the new server",
            ["Status"] = status,
            ["DurationMinutes"] = 480,
            ["EstimateMinutes"] = 480,
        };

        if (remaining is { } minutes)
        {
            data["RemainingMinutes"] = minutes;
        }

        // Act
        var errors = await kit.RunAsync(services => RecipeRoundTrip.RunAsync(
            ActivatorUtilities.CreateInstance<ProjectTasksRecipeStep>(services),
            new JsonObject { ["name"] = ProjectsConstants.RecipeSteps.ProjectTasks, [ProjectTasksRecipeStep.EntriesName] = new JsonArray(data) }));
        var tasks = await kit.RunAsync(services => services.GetRequiredService<ProjectTaskStore>().ListByProjectAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(expected, Assert.Single(tasks).RemainingMinutes);
    }

    private sealed class UnbilledAgreementCloseCheck : IProjectCloseCheck
    {
        public Task<IReadOnlyList<ProjectCloseBlocker>> GetBlockersAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ProjectCloseBlocker>>(project.AgreementId == "agr-unbilled" ? [new ProjectCloseBlocker(ProjectsConstants.CloseBlockers.UnbilledItems, "Work is not billed.", 1)] : []);
    }
}
