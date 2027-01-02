using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// Project templates (WP09-T03): a project made from a template copies its phases, tasks with their work roles,
/// dependencies and budget under new ids, and is scheduled; a template's dependencies may not go round in a circle.
/// </summary>
public sealed class ProjectTemplatesTests
{
    [Fact]
    public async Task Template_CopyFidelity()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var template = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<ProjectTemplate>>();
            var created = await manager.NewAsync();

            created.Name = "Workstation migration";
            created.TypeId = "type-migration";
            created.BillingMethod = ProjectBillingMethod.FixedPrice;
            created.Phases = [new ProjectPhase { Id = "plan", Name = "Plan", Order = 1 }, new ProjectPhase { Id = "deliver", Name = "Deliver", Order = 2 }, new ProjectPhase { Id = "pilot", Name = "Pilot", Order = 1, ParentPhaseId = "deliver" }];
            created.Tasks =
            [
                new ProjectTemplateTask { Id = "survey", Title = "Survey", PhaseId = "plan", WorkRoleId = "role-pm", DurationMinutes = 960, EstimateMinutes = 900 },
                new ProjectTemplateTask { Id = "migrate", Title = "Migrate", PhaseId = "pilot", WorkRoleId = "role-tech", DurationMinutes = 480, EstimateMinutes = 480, Dependencies = [new ProjectTaskDependency { PredecessorTaskId = "survey", Type = ProjectDependencyType.FinishToStart, LagMinutes = 60 }] },
                new ProjectTemplateTask { Id = "signoff", Title = "Sign-off", PhaseId = "deliver", DurationMinutes = 0, BillingTrigger = true, Dependencies = [new ProjectTaskDependency { PredecessorTaskId = "migrate" }] },
            ];
            created.BudgetLines = [new ProjectBudgetLine { PhaseId = "deliver", Category = ProjectCostCategory.Labor, Hours = 24, Amount = 1800 }];

            var validation = await manager.ValidateAsync(created);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(created);

            return created;
        });

        // Act
        var result = await kit.RunAsync(async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync();

            project.Name = "Acme migration";
            project.AccountId = "acc-acme";
            project.StartDate = new DateOnly(2026, 12, 7);

            return await services.GetRequiredService<IProjectTemplateService>().CreateProjectAsync(template.ItemId, project, TestContext.Current.CancellationToken);
        });
        var tasks = await kit.RunAsync(services => services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(result.Value.ItemId, TestContext.Current.CancellationToken));

        // Assert: the structure, roles, links and budget are the template's, under the project's own ids.
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        var project = result.Value;
        var phaseOf = project.Phases.ToDictionary(phase => phase.Name, phase => phase.Id);

        Assert.Equal((template.ItemId, "type-migration", ProjectBillingMethod.FixedPrice, "acc-acme"), (project.TemplateId, project.TypeId, project.BillingMethod, project.AccountId));
        Assert.Equal(["Plan", "Deliver", "Pilot"], project.Phases.Select(phase => phase.Name));
        Assert.DoesNotContain(project.Phases, phase => phase.Id is "plan" or "deliver" or "pilot");
        Assert.Equal(phaseOf["Deliver"], project.Phases.Single(phase => phase.Name == "Pilot").ParentPhaseId);
        Assert.Equal(["Survey", "Migrate", "Sign-off"], tasks.Select(task => task.Title));
        Assert.Equal(["role-pm", "role-tech", null], tasks.Select(task => task.WorkRoleId));
        Assert.All(tasks, task => Assert.Null(task.AssigneeUserId));
        Assert.Equal([phaseOf["Plan"], phaseOf["Pilot"], phaseOf["Deliver"]], tasks.Select(task => task.PhaseId));
        Assert.Equal(tasks[0].ItemId, Assert.Single(tasks[1].Dependencies).PredecessorTaskId);
        Assert.Equal(60, tasks[1].Dependencies[0].LagMinutes);
        Assert.Equal(tasks[1].ItemId, Assert.Single(tasks[2].Dependencies).PredecessorTaskId);
        Assert.True(tasks[2].IsMilestone && tasks[2].BillingTrigger);
        Assert.Equal((ProjectCostCategory.Labor, 24m, 1800m, phaseOf["Deliver"]), (project.BudgetLines[0].Category, project.BudgetLines[0].Hours, project.BudgetLines[0].Amount, project.BudgetLines[0].PhaseId));
        Assert.All(tasks, task => Assert.NotNull(task.StartUtc));
        Assert.Equal((960, 480), (project.Phases.Single(phase => phase.Name == "Plan").EffortMinutes, project.Phases.Single(phase => phase.Name == "Deliver").EffortMinutes));
    }

    [Fact]
    public async Task Template_WithACycle_Refused()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();

        // Act
        var validation = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<ProjectTemplate>>();
            var template = await manager.NewAsync();

            template.Name = "Loop";
            template.Tasks =
            [
                new ProjectTemplateTask { Id = "a", Title = "A", DurationMinutes = 60, Dependencies = [new ProjectTaskDependency { PredecessorTaskId = "b" }] },
                new ProjectTemplateTask { Id = "b", Title = "B", DurationMinutes = 60, Dependencies = [new ProjectTaskDependency { PredecessorTaskId = "a" }] },
            ];

            return await manager.ValidateAsync(template);
        });

        // Assert
        Assert.False(validation.Succeeded);
    }
}
