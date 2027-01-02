using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Drivers;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.ResourcePlanning;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.ViewModels;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The fixes of the professional services review for projects: a change under a project's lock reads the project fresh and commits before
/// the lock is released, so two change orders approved together both add their line; a project form opened before a
/// change order was approved keeps the change order's line; a task with costs on the project can't be deleted; a
/// cancelled project is deleted with its tasks; a pin before the project's start is refused when the task is saved;
/// the open tasks of a cancelled project take nobody's capacity; and the template editor keeps every predecessor.
/// </summary>
public sealed class ProjectLockedChangesTests
{
    // The week of Monday 7 December 2026, in UTC.
    private static readonly DateTime _weekStart = new(2026, 12, 7, 5, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _weekEnd = new(2026, 12, 14, 5, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ChangeOrderApproved_WhileTheSessionHoldsAStaleProject_KeepsTheOtherChangeOrdersLine()
    {
        // Arrange: two submitted change orders of one project.
        await using var kit = await ProjectsKit.CreateAsync(services => services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock, KeyedDistributedLock>());
        var project = await kit.AddProjectAsync(project => project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 10, Amount = 900 }]);
        var first = await SubmittedChangeOrderAsync(kit, project.ItemId, "First site", 100);
        var second = await SubmittedChangeOrderAsync(kit, project.ItemId, "Second site", 200);

        // Act: this unit of work read the project, then another approved the first change order, then this one approves
        // the second.
        var approved = await kit.RunAsync(async services =>
        {
            Assert.NotNull(await services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken));

            var other = await kit.RunAsync(others => others.GetRequiredService<IChangeOrderService>().ApproveAsync(first, null, "sponsor", null, TestContext.Current.CancellationToken));

            Assert.True(other.Succeeded, string.Join(" ", other.Errors));

            return await services.GetRequiredService<IChangeOrderService>().ApproveAsync(second, null, "sponsor", null, TestContext.Current.CancellationToken);
        });
        var stored = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal([null, first, second], stored.BudgetLines.Select(line => line.ChangeOrderId));
        Assert.Equal(1200m, stored.BudgetLines.Sum(line => line.Amount));
    }

    [Fact]
    public async Task TwoChangeOrders_ApprovedAtOnce_BothAddTheirLine()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync(services => services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock, KeyedDistributedLock>());
        var project = await kit.AddProjectAsync(project => project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 10, Amount = 900 }]);
        var ids = new List<string>();

        for (var i = 1; i <= 4; i++)
        {
            ids.Add(await SubmittedChangeOrderAsync(kit, project.ItemId, $"Site {i}", 100 * i));
        }

        // Act: each approval reads the project first, as the page does, then approves in its own unit of work.
        var results = await Task.WhenAll(ids.Select(id => Task.Run(() => kit.RunAsync(async services =>
        {
            await services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IChangeOrderService>().ApproveAsync(id, null, "sponsor", null, TestContext.Current.CancellationToken);
        }), TestContext.Current.CancellationToken)));
        var stored = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.All(results, result => Assert.True(result.Succeeded, string.Join(" ", result.Errors)));
        Assert.Equal(ids.Order(StringComparer.Ordinal), stored.BudgetLines.Where(line => line.ChangeOrderId is not null).Select(line => line.ChangeOrderId).Order(StringComparer.Ordinal));
        Assert.Equal(1900m, stored.BudgetLines.Sum(line => line.Amount));
    }

    [Fact]
    public async Task ProjectForm_OpenedBeforeAChangeOrder_KeepsTheChangeOrdersLine()
    {
        // Arrange: the stored project has a change order's line the form never showed, and the form posts only its own
        // line (changed) and a forged change order line.
        var project = new Project
        {
            ItemId = "project-1",
            Name = "Migration",
            StartDate = new DateOnly(2026, 12, 7),
            Currency = "USD",
            BudgetLines =
            [
                new ProjectBudgetLine { Id = "own", Category = ProjectCostCategory.Labor, Hours = 10, Amount = 900 },
                new ProjectBudgetLine { Id = "co-line", Category = ProjectCostCategory.Labor, Hours = 8, Amount = 720, ChangeOrderId = "co-1" },
            ],
        };
        var updater = new ModelsUpdater(
            new ProjectViewModel { Name = "Migration", Currency = "USD" },
            new ProjectScheduleTeamViewModel { StartDate = new DateOnly(2026, 12, 7) },
            new ProjectPhasesViewModel(),
            new ProjectBudgetLinesViewModel
            {
                Lines =
                [
                    new ProjectBudgetRow { Id = "own", Category = ProjectCostCategory.Labor, Hours = 12, Amount = 1000 },
                    new ProjectBudgetRow { Id = "forged", Category = ProjectCostCategory.Labor, Hours = 1, Amount = 5000, ChangeOrderId = "co-2" },
                ],
            });

        // Act
        await ProjectDriver().UpdateAsync(project, new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, updater));

        // Assert: the change order's line as stored, and the form's own line as posted.
        Assert.Equal(["co-line", "own"], project.BudgetLines.Select(line => line.Id).Order(StringComparer.Ordinal));
        Assert.Equal((8m, 720m, "co-1"), project.BudgetLines.Where(line => line.Id == "co-line").Select(line => (line.Hours, line.Amount, line.ChangeOrderId)).Single());
        Assert.Equal(1000m, project.BudgetLines.Single(line => line.Id == "own").Amount);
    }

    [Fact]
    public async Task TaskWithApprovedTime_CantBeDeleted()
    {
        // Arrange: approved time on the task is a cost of the project.
        var taskIds = new List<string>();
        var source = new Mock<IProjectCostSource>();

        source.Setup(value => value.GetCostsAsync(It.IsAny<Project>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Project _, IReadOnlyCollection<string> ids, CancellationToken _) => [.. taskIds.Where(ids.Contains).Select(id => new ProjectCost { TaskId = id, Category = ProjectCostCategory.Labor, Amount = 120, Minutes = 120, Currency = "USD" })]);

        await using var kit = await ProjectsKit.CreateAsync(services => services.AddSingleton(source.Object));
        var project = await kit.AddProjectAsync();
        var worked = (await kit.AddTaskAsync(project.ItemId, "Worked", 480)).Value;
        var untouched = (await kit.AddTaskAsync(project.ItemId, "Untouched", 480)).Value;

        taskIds.Add(worked.ItemId);

        // Act
        var refused = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().DeleteAsync(worked.ItemId, TestContext.Current.CancellationToken));
        var deleted = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().DeleteAsync(untouched.ItemId, TestContext.Current.CancellationToken));
        var left = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("approved time", Assert.Single(refused), StringComparison.Ordinal);
        Assert.Empty(deleted);
        Assert.Equal(["Worked"], left.Select(task => task.Title));
    }

    [Fact]
    public async Task CancelledProject_IsDeletedWithItsTasks()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        await kit.AddTaskAsync(project.ItemId, "Design", 480);
        await kit.AddTaskAsync(project.ItemId, "Build", 960);
        var cancelled = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Cancelled, "pm", TestContext.Current.CancellationToken));

        // Act
        var errors = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().DeleteAsync(project.ItemId, TestContext.Current.CancellationToken));
        var (found, tasks) = await kit.RunAsync(async services => (
            await services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(project.ItemId, TestContext.Current.CancellationToken)));

        // Assert
        Assert.True(cancelled.Succeeded, string.Join(" ", cancelled.Errors));
        Assert.Empty(errors);
        Assert.Null(found);
        Assert.Empty(tasks);
    }

    [Fact]
    public async Task ActiveProject_IsNotDeleted()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        await kit.AddTaskAsync(project.ItemId, "Design", 480);
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Active, "pm", TestContext.Current.CancellationToken));

        // Act
        var errors = await kit.RunAsync(services => services.GetRequiredService<IProjectService>().DeleteAsync(project.ItemId, TestContext.Current.CancellationToken));
        var tasks = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Single(errors);
        Assert.Single(tasks);
    }

    [Fact]
    public async Task PinBeforeTheProjectStarts_IsRefusedWhenTheTaskIsSaved()
    {
        // Arrange: the project starts Monday 7 December 2026.
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var design = (await kit.AddTaskAsync(project.ItemId, "Design", 480)).Value;

        // Act: a pin on Friday 4 December, then one on the start day.
        var early = await kit.AddTaskAsync(project.ItemId, "Kickoff", 60, task => task.PinnedStartUtc = new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc));
        var onTime = await kit.AddTaskAsync(project.ItemId, "Kickoff", 60, task => task.PinnedStartUtc = new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Utc));
        var schedule = await kit.RunAsync(services => services.GetRequiredService<IProjectScheduleService>().RecalculateAsync(project.ItemId, TestContext.Current.CancellationToken));

        // Assert: the early pin is refused, so the schedule is still worked out.
        Assert.False(early.Succeeded);
        Assert.Contains(early.Errors, error => error.Contains("pinned before the project starts", StringComparison.Ordinal));
        Assert.True(onTime.Succeeded, string.Join(" ", onTime.Errors));
        Assert.True(schedule.Succeeded, schedule.Error);
        Assert.NotNull(design);
    }

    [Fact]
    public async Task CancelledProject_TakesNobodysCapacity()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(project => project.ManagerUserId = "pm");
        await kit.AddTaskAsync(project.ItemId, "Design", 960, task => task.AssigneeUserId = "ana");
        await kit.RunAsync(services => services.GetRequiredService<IProjectService>().ChangeStatusAsync(project.ItemId, ProjectStatus.Cancelled, "pm", TestContext.Current.CancellationToken));
        var viewer = ProjectsKit.User("pm", ProjectsPermissions.ViewOwnProjects);
        var query = new WorkItemQuery { FromUtc = _weekStart, ToUtc = _weekEnd, People = [new WorkItemPerson("staff-ana", "ana")] };
        var history = new WorkItemQuery { FromUtc = _weekStart, ToUtc = _weekEnd, People = [new WorkItemPerson("staff-ana", "ana")], IncludeClosed = true };

        // Act
        var open = await kit.RunAsync(services => ActivatorUtilities.CreateInstance<ProjectTaskWorkItemSource>(services).ListAsync(query, viewer, TestContext.Current.CancellationToken));
        var all = await kit.RunAsync(services => ActivatorUtilities.CreateInstance<ProjectTaskWorkItemSource>(services).ListAsync(history, viewer, TestContext.Current.CancellationToken));

        // Assert: left off the board, and no effort when asked for with closed work.
        Assert.Empty(open);
        Assert.Equal(0, Assert.Single(all).EffortMinutes);
    }

    [Fact]
    public async Task TemplateEditor_KeepsEveryPredecessorOfATask()
    {
        // Arrange: Review depends on Design and on Build (finish to finish, a two-hour lag), as in the Professional Services recipe's
        // onboarding template.
        var template = new ProjectTemplate
        {
            Name = "Onboarding",
            Tasks =
            [
                new ProjectTemplateTask { Id = "design", Title = "Design", DurationMinutes = 480 },
                new ProjectTemplateTask { Id = "build", Title = "Build", DurationMinutes = 960 },
                new ProjectTemplateTask
                {
                    Id = "review",
                    Title = "Review",
                    DurationMinutes = 120,
                    Dependencies =
                    [
                        new ProjectTaskDependency { PredecessorTaskId = "design" },
                        new ProjectTaskDependency { PredecessorTaskId = "build", Type = ProjectDependencyType.FinishToFinish, LagMinutes = 120 },
                    ],
                },
            ],
        };
        var driver = TemplateDriver();
        var editor = new ProjectTemplateTasksViewModel();

        // The editor shows one dependency row a predecessor; the same rows are posted back, with a duplicate and a row
        // naming the task itself.
        foreach (var task in template.Tasks)
        {
            editor.Tasks.Add(new ProjectTemplateTaskRow { Id = task.Id, Title = task.Title, DurationHours = task.DurationMinutes / 60m });
        }

        editor.Dependencies.AddRange(
        [
            new ProjectTemplateDependencyRow { TaskId = "review", PredecessorId = "design" },
            new ProjectTemplateDependencyRow { TaskId = "review", PredecessorId = "build", Type = ProjectDependencyType.FinishToFinish, LagHours = 2 },
            new ProjectTemplateDependencyRow { TaskId = "review", PredecessorId = "build" },
            new ProjectTemplateDependencyRow { TaskId = "review", PredecessorId = "review" },
        ]);

        var updater = new ModelsUpdater(new ProjectTemplateViewModel { Name = "Onboarding", Active = true }, new ProjectPhasesViewModel(), editor, new ProjectBudgetLinesViewModel());

        // Act
        await driver.UpdateAsync(template, new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, updater));

        // Assert
        var review = template.Tasks.Single(task => task.Id == "review");
        Assert.Equal(
            [("design", ProjectDependencyType.FinishToStart, 0), ("build", ProjectDependencyType.FinishToFinish, 120)],
            review.Dependencies.Select(dependency => (dependency.PredecessorTaskId, dependency.Type, dependency.LagMinutes)));
        Assert.Empty(template.Tasks.Single(task => task.Id == "design").Dependencies);
    }

    private static async Task<string> SubmittedChangeOrderAsync(ProjectsKit kit, string projectId, string title, decimal amount)
    {
        var created = await kit.RunAsync(async services =>
        {
            var changeOrder = await services.GetRequiredService<ICatalogManager<ChangeOrder>>().NewAsync();

            changeOrder.ProjectId = projectId;
            changeOrder.Title = title;
            changeOrder.Category = ProjectCostCategory.Labor;
            changeOrder.EffortDeltaMinutes = 60;
            changeOrder.AmountDelta = amount;

            return await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, TestContext.Current.CancellationToken);
        });

        Assert.True(created.Succeeded, string.Join(" ", created.Errors));

        var submitted = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return created.Value.ItemId;
    }

    private static ProjectDisplayDriver ProjectDriver()
    {
        var authorization = new Mock<IAuthorizationService>();

        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return new ProjectDisplayDriver(
            Mock.Of<ICatalog<ProjectType>>(),
            Mock.Of<IOpenHoursService>(),
            Mock.Of<IContentManager>(),
            authorization.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = ProjectsKit.User("pm", ProjectsPermissions.ViewProjectFinancials) } },
            Array.Empty<IProductCurrencyProvider>(),
            new ProjectReferenceCheck(Mock.Of<IRecordDirectory>(), Mock.Of<IContentManager>(), Mock.Of<IAccountContentTypeProvider>(), RecipeRoundTrip.Localizer<ProjectReferenceCheck>()),
            RecipeRoundTrip.Localizer<ProjectDisplayDriver>());
    }

    private static ProjectTemplateDisplayDriver TemplateDriver()
        => new(
            Mock.Of<ICatalog<ProjectType>>(),
            Mock.Of<ICatalog<WorkRole>>(),
            RecipeRoundTrip.Localizer<ProjectTemplateDisplayDriver>());

    /// <summary>
    /// Fills each model type the driver asks for from the object given for it, as the posted form would.
    /// </summary>
    private sealed class ModelsUpdater : IUpdateModel
    {
        private readonly Dictionary<Type, object> _sources;

        public ModelsUpdater(params object[] sources)
        {
            _sources = sources.ToDictionary(source => source.GetType());
        }

        public Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary ModelState { get; } = new();

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
            where TModel : class
            => TryUpdateModelAsync(model, string.Empty);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
            where TModel : class
        {
            if (!_sources.TryGetValue(typeof(TModel), out var source))
            {
                return Task.FromResult(false);
            }

            foreach (var property in typeof(TModel).GetProperties().Where(property => property.CanRead && property.CanWrite))
            {
                property.SetValue(model, property.GetValue(source));
            }

            return Task.FromResult(true);
        }

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params System.Linq.Expressions.Expression<Func<TModel, object>>[] includeExpressions)
            where TModel : class
            => TryUpdateModelAsync(model, prefix);

        public bool TryValidateModel(object model)
            => true;

        public bool TryValidateModel(object model, string prefix)
            => true;
    }
}
