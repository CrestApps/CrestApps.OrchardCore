using CrestApps.Core.Services;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Expenses.Billing;
using CrestApps.OrchardCore.Expenses.Drivers;
using CrestApps.OrchardCore.Expenses.Integrations;
using CrestApps.OrchardCore.Expenses.Migrations;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Navigation;
using CrestApps.OrchardCore.Expenses.Portability;
using CrestApps.OrchardCore.Expenses.Reports;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Expenses.Workflows;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Registers expense categories, policies, mileage rates and reports, their pages, receipts and settings.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ExpensesConstants.CollectionName));
        services.AddExpensesCore();
        services.AddPermissionProvider<ExpensesPermissionsProvider>();
        services.AddIndexProvider<ExpenseReportIndexProvider>();
        services.AddIndexProvider<ExpenseItemIndexProvider>();
        services.AddIndexProvider<ExpenseCategoryIndexProvider>();
        services.AddIndexProvider<ExpensePolicyIndexProvider>();
        services.AddIndexProvider<MileageRateIndexProvider>()
            .AddIndexNumberReading();
        services.AddDataMigration<ExpensesMigrations>();
        services.AddDisplayDriver<ExpenseReport, ExpenseReportDisplayDriver>();
        services.AddDisplayDriver<ExpenseCategory, ExpenseCategoryDisplayDriver>();
        services.AddDisplayDriver<ExpensePolicy, ExpensePolicyDisplayDriver>();
        services.AddDisplayDriver<MileageRate, MileageRateDisplayDriver>();
        services.AddSiteDisplayDriver<ExpenseSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ExpensesConstants.SettingsGroupId, ExpensesPermissions.ManageExpensePolicies);
        services.AddNavigationProvider<ExpensesAdminMenu>();
        services.AddAttachmentAccessProvider<ExpenseReceiptAccess>();
        services.AddScoped<ExpenseReferenceAccess>();
        services.AddPersonalDataContributor<ExpensePersonalDataContributor>();
    }
}

/// <summary>
/// With Projects on, the approved expenses charged to a project are a cost of it.
/// </summary>
[RequireFeatures(ProjectsConstants.Features.Projects)]
public sealed class ProjectsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddProjectCostSource<ProjectExpenseCostSource>();
    }
}

/// <summary>
/// With Agreements on, the approved expenses spent under an agreement are a cost of it in its profitability.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementProfitabilitySource, ExpenseAgreementProfitabilitySource>());
    }
}

/// <summary>
/// With Payroll on, what approved expense reports owe their people is a pay input on the reimbursement pay code.
/// </summary>
[RequireFeatures(PayrollConstants.Features.Payroll)]
public sealed class PayrollStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPayInputSource<ExpenseReimbursementPayInputSource>();
    }
}

/// <summary>
/// Expense Billing: approved billable expenses become billable items for billing review, once each.
/// </summary>
[Feature(ExpensesConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ExpenseBiller>();
        services.AddExpenseObserver<ExpenseBillingObserver>();
        services.AddBillableItemSource(
            ExpensesConstants.BillableSourceType,
            LocalizationSource.Create<BillingStartup>("Expenses"),
            LocalizationSource.Create<BillingStartup>("Expenses (approved rebillable expenses)"));
    }
}

/// <summary>
/// Expense Billing with Agreements: an agreement's editor says whether its expenses are billed, and at what markup.
/// </summary>
[Feature(ExpensesConstants.Features.Billing)]
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementBillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<Agreement, AgreementExpenseTermsDisplayDriver>();
    }
}

/// <summary>
/// Imports expense categories, policies, mileage rates and reports with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ExpenseCategoriesRecipeStep>();
        services.AddRecipeExecutionStep<ExpensePoliciesRecipeStep>();
        services.AddRecipeExecutionStep<MileageRatesRecipeStep>();
        services.AddRecipeExecutionStep<ExpenseReportsRecipeStep>();
    }
}

/// <summary>
/// Exports expense categories, policies, mileage rates and reports with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ExpenseCategoriesDeploymentSource, ExpenseCategoriesDeploymentStep, SummaryDeploymentStepDisplayDriver<ExpenseCategoriesDeploymentStep>>();
        services.AddDeployment<ExpensePoliciesDeploymentSource, ExpensePoliciesDeploymentStep, SummaryDeploymentStepDisplayDriver<ExpensePoliciesDeploymentStep>>();
        services.AddDeployment<MileageRatesDeploymentSource, MileageRatesDeploymentStep, SummaryDeploymentStepDisplayDriver<MileageRatesDeploymentStep>>();
        services.AddDeployment<ExpenseReportsDeploymentSource, ExpenseReportsDeploymentStep, SummaryDeploymentStepDisplayDriver<ExpenseReportsDeploymentStep>>();
    }
}

/// <summary>
/// Describes the Expenses recipe and deployment steps and settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ExpenseCategoriesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ExpensePoliciesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, MileageRatesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ExpenseReportsRecipeStepSchema>();
        services.AddDeploymentStepSchema<ExpenseCategoriesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ExpensePoliciesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<MileageRatesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ExpenseReportsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, ExpenseSettingsSchema>();
    }
}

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

/// <summary>
/// Exposes expense reports and expenses as the Expenses data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<ExpensesReportDataSource>()
            .AddScoped<IExpensesReportDataSet, ExpenseReportsDataSet>()
            .AddScoped<IExpensesReportDataSet, ExpenseItemsDataSet>();
    }
}

/// <summary>
/// Provides the Expenses permissions.
/// </summary>
internal sealed class ExpensesPermissionsProvider : IPermissionProvider
{
    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult<IEnumerable<Permission>>(ExpensesPermissions.All);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = ExpensesPermissions.All,
            },
        ];
}
