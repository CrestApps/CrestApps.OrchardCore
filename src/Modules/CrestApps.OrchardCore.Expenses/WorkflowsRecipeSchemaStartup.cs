using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Expenses.Workflows;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Describes the Expenses workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<ExpenseReportSubmittedEventSchema>()
            .AddWorkflowActivitySchema<ExpenseReportApprovedEventSchema>()
            .AddWorkflowActivitySchema<ExpenseReportRejectedEventSchema>()
            .AddWorkflowActivitySchema<ExpenseReportReimbursedEventSchema>()
            .AddWorkflowActivitySchema<ExpenseCategoryChangedEventSchema>()
            .AddWorkflowActivitySchema<ExpensePolicyChangedEventSchema>()
            .AddWorkflowActivitySchema<MileageRateChangedEventSchema>()
            .AddWorkflowActivitySchema<ApproveExpenseReportTaskSchema>()
            .AddWorkflowActivitySchema<RejectExpenseReportTaskSchema>()
            .AddWorkflowActivitySchema<MarkExpenseReportReimbursedTaskSchema>()
            .AddWorkflowActivitySchema<SetExpenseCategoryEnabledTaskSchema>()
            .AddWorkflowActivitySchema<AddMileageRateTaskSchema>();
    }
}
