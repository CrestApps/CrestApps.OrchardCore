using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows.Activities;
using CrestApps.OrchardCore.Recipes.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Recipes;

/// <summary>
/// Registers services and configuration for the WorkflowRecipe feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IWorkflowActivitySchemaService, WorkflowActivitySchemaService>();
        services.AddScoped<IRecipeStep, WorkflowTypeRecipeStep>();

        services
            .AddWorkflowActivitySchema<CommitTransactionTaskSchema>()
            .AddWorkflowActivitySchema<CorrelateTaskSchema>()
            .AddWorkflowActivitySchema<ExecuteWorkflowTaskSchema>()
            .AddWorkflowActivitySchema<ForEachTaskSchema>()
            .AddWorkflowActivitySchema<ForLoopTaskSchema>()
            .AddWorkflowActivitySchema<ForkTaskSchema>()
            .AddWorkflowActivitySchema<IfElseTaskSchema>()
            .AddWorkflowActivitySchema<JobRunCompletedEventSchema>()
            .AddWorkflowActivitySchema<JoinTaskSchema>()
            .AddWorkflowActivitySchema<LiquidTaskSchema>()
            .AddWorkflowActivitySchema<LogTaskSchema>()
            .AddWorkflowActivitySchema<NotifyTaskSchema>()
            .AddWorkflowActivitySchema<RunJobTaskSchema>()
            .AddWorkflowActivitySchema<ScriptTaskSchema>()
            .AddWorkflowActivitySchema<SetOutputTaskSchema>()
            .AddWorkflowActivitySchema<SetPropertyTaskSchema>()
            .AddWorkflowActivitySchema<SetVariableTaskSchema>()
            .AddWorkflowActivitySchema<StartedByWorkflowEventSchema>()
            .AddWorkflowActivitySchema<WhileLoopTaskSchema>()
            .AddWorkflowActivitySchema<WorkflowFaultEventSchema>();
    }
}
