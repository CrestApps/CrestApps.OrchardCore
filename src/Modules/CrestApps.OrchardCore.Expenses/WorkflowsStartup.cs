using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Expenses.Workflows;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Starts workflows when expense reports move and the expense records change, and moves them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ExpenseReportSubmittedEvent, ExpensesEventDisplayDriver<ExpenseReportSubmittedEvent>>();
        services.AddActivity<ExpenseReportApprovedEvent, ExpensesEventDisplayDriver<ExpenseReportApprovedEvent>>();
        services.AddActivity<ExpenseReportRejectedEvent, ExpensesEventDisplayDriver<ExpenseReportRejectedEvent>>();
        services.AddActivity<ExpenseReportReimbursedEvent, ExpensesEventDisplayDriver<ExpenseReportReimbursedEvent>>();
        services.AddActivity<ExpenseCategoryChangedEvent, ExpensesEventDisplayDriver<ExpenseCategoryChangedEvent>>();
        services.AddActivity<ExpensePolicyChangedEvent, ExpensesEventDisplayDriver<ExpensePolicyChangedEvent>>();
        services.AddActivity<MileageRateChangedEvent, ExpensesEventDisplayDriver<MileageRateChangedEvent>>();
        services.AddActivity<ApproveExpenseReportTask, ExpensesTaskDisplayDriver<ApproveExpenseReportTask>>();
        services.AddActivity<RejectExpenseReportTask, ExpensesTaskDisplayDriver<RejectExpenseReportTask>>();
        services.AddActivity<MarkExpenseReportReimbursedTask, ExpensesTaskDisplayDriver<MarkExpenseReportReimbursedTask>>();
        services.AddActivity<SetExpenseCategoryEnabledTask, ExpensesTaskDisplayDriver<SetExpenseCategoryEnabledTask>>();
        services.AddActivity<AddMileageRateTask, ExpensesTaskDisplayDriver<AddMileageRateTask>>();
        services.AddExpenseObserver<ExpenseReportWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ExpenseCategory>, ExpenseCategoryWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ExpensePolicy>, ExpensePolicyWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<MileageRate>, MileageRateWorkflowHandler>());
    }
}
