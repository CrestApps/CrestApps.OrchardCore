using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.TimeTracker.Approvals.PersonalData;
using CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Services;
using OrchardCore.BackgroundTasks;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.TimeTracker.Approvals.Deployments;
using CrestApps.OrchardCore.TimeTracker.Approvals.Drivers;
using CrestApps.OrchardCore.TimeTracker.Approvals.Migrations;
using CrestApps.OrchardCore.TimeTracker.Approvals.Navigation;
using CrestApps.OrchardCore.TimeTracker.Approvals.Recipes;
using CrestApps.OrchardCore.TimeTracker.Approvals.Reports;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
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

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Registers time approval: the approvals and their index, the approval type, the lock on approved time, the pages and
/// the menu.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddPermissionProvider<TimeApprovalPermissionsProvider>();
        services.AddIndexProvider<TimeApprovalIndexProvider>();
        services.AddDataMigration<TimeApprovalMigrations>();

        services.TryAddScoped<TimeApprovalStore>();
        services.TryAddScoped<TimeApprovalManager>();
        services.TryAddScoped<ICatalogManager<TimeApproval>>(serviceProvider => serviceProvider.GetRequiredService<TimeApprovalManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TimeApproval>, TimeApprovalHandler>());
        services.TryAddScoped<TimeStageBilling>();
        services.TryAddScoped<TimeApprovalPeriodReader>();
        services.TryAddScoped<TimeApprovalSubmission>();
        services.TryAddScoped<TimeEntryLockBypass>();
        services.TryAddScoped<TimeApprovalService>();
        services.TryAddScoped<ITimeApprovalService>(serviceProvider => serviceProvider.GetRequiredService<TimeApprovalService>());
        services.TryAddScoped<ITimeApprovalAccessService, TimeApprovalAccessService>();
        services.TryAddScoped<TimeApprovalPolicySeeder>();
        services.AddTimeEntryLock<TimeApprovalEntryLock>();
        services.AddPersonalDataContributor<TimeApprovalPersonalDataContributor>();
        services.AddApprovalType<TimeApprovalTypeHandler>(TimeTrackerConstants.ApprovalSubjectKind, type =>
        {
            type.DisplayName = LocalizationSource.Create<TimeApprovalTypeHandler>("Time");
            type.Description = LocalizationSource.Create<TimeApprovalTypeHandler>("A person's time for a period, approved before it is billed or paid.");
            // The type moves money, so an e-mailed decision link asks the approver to sign in: a forwarded e-mail is not enough.
            type.RequireSignedInDecision = true;
        });

        services.AddDisplayDriver<TimeApproval, TimeApprovalDisplayDriver>();
        services.AddNavigationProvider<TimeApprovalsAdminMenu>();

        // Posting: rate snapshots, billable items with Invoicing Billing on, and the retry of failed postings.
        services.TryAddScoped<ITimeEntryPostingService, TimeEntryPostingService>();
        services.AddBillableItemSource(
            TimeEntryPostingService.SourceType,
            LocalizationSource.Create<Startup>("Time"),
            LocalizationSource.Create<Startup>("Time (approved time posted by time approval)"));
        services.AddSingleton<IBackgroundTask, TimeApprovalPostingBackgroundTask>();
    }
}

/// <summary>
/// Reads how much of the time charged to an agreement it covers, from its entitlement balances, and gives the
/// agreement's profitability what the time cost.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeChargeCoverageProvider, AgreementTimeCoverageProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementUsageProvider, TimeAgreementUsageProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementProfitabilitySource, TimeAgreementProfitabilitySource>());

        // Posting draws retainers by the time it bills, so agreements may have them.
        services.AddAgreementBilling(options => options.MoneyEntitlements = true);
    }
}

/// <summary>
/// Approves a period of a time clock worker's time when their Workforce timesheet for it is approved.
/// </summary>
[RequireFeatures(WorkforceConstants.Features.TimeClock)]
public sealed class WorkforceStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimesheetObserver, WorkforceTimesheetApprovalObserver>());
    }
}

/// <summary>
/// With Payroll on: a person's approval period is their pay period, and approved time can be handed to payroll as pay
/// inputs under the pay code of <b>Settings &gt; Time Approval</b>.
/// </summary>
[RequireFeatures(PayrollConstants.Features.Payroll)]
public sealed class PayrollStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalPeriodProvider, PayScheduleTimeApprovalPeriodProvider>());
        services.AddPayInputSource<TimeApprovalPayInputSource>();
        services.AddSiteDisplayDriver<TimeApprovalSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(TimeTrackerConstants.ApprovalSettingsGroupId, TimeTrackerPermissions.ManageTimeTrackerSettings);
        services.AddNavigationProvider<TimeApprovalSettingsAdminMenu>();
    }
}

/// <summary>
/// Imports time approvals from recipes.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<TimeApprovalsRecipeStep>();
    }
}

/// <summary>
/// Exports time approvals with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<TimeApprovalsDeploymentSource, TimeApprovalsDeploymentStep, SummaryDeploymentStepDisplayDriver<TimeApprovalsDeploymentStep>>();
    }
}

/// <summary>
/// Describes the time approvals recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TimeApprovalsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TimeApprovalsDeploymentStepSchema>();
    }
}

/// <summary>
/// Describes the settings of approved time in payroll to CrestApps Recipes, when Payroll is on.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, PayrollConstants.Features.Payroll)]
public sealed class PayrollRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, TimeApprovalSettingsSchema>();
}

/// <summary>
/// Starts workflows when time approvals change, and changes them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<TimeApprovalChangedEvent, TimeApprovalEventDisplayDriver<TimeApprovalChangedEvent>>();
        services.AddActivity<TimeApprovalSubmittedEvent, TimeApprovalEventDisplayDriver<TimeApprovalSubmittedEvent>>();
        services.AddActivity<TimeApprovalApprovedEvent, TimeApprovalEventDisplayDriver<TimeApprovalApprovedEvent>>();
        services.AddActivity<TimeApprovalRejectedEvent, TimeApprovalEventDisplayDriver<TimeApprovalRejectedEvent>>();
        services.AddActivity<TimeApprovalRecalledEvent, TimeApprovalEventDisplayDriver<TimeApprovalRecalledEvent>>();
        services.AddActivity<TimeApprovalPostedEvent, TimeApprovalEventDisplayDriver<TimeApprovalPostedEvent>>();
        services.AddActivity<TimeEntryPostedEvent, TimeApprovalEventDisplayDriver<TimeEntryPostedEvent>>();
        services.AddActivity<SubmitTimeApprovalTask, TimeApprovalTaskDisplayDriver<SubmitTimeApprovalTask>>();
        services.AddActivity<RecallTimeApprovalTask, TimeApprovalTaskDisplayDriver<RecallTimeApprovalTask>>();
        services.AddActivity<PostTimeApprovalTask, TimeApprovalTaskDisplayDriver<PostTimeApprovalTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalObserver, TimeApprovalWorkflowObserver>());
    }
}

/// <summary>
/// Describes the time approval workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<TimeApprovalChangedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalSubmittedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalApprovedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalRejectedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalRecalledEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalPostedEventSchema>()
            .AddWorkflowActivitySchema<TimeEntryPostedEventSchema>()
            .AddWorkflowActivitySchema<SubmitTimeApprovalTaskSchema>()
            .AddWorkflowActivitySchema<RecallTimeApprovalTaskSchema>()
            .AddWorkflowActivitySchema<PostTimeApprovalTaskSchema>();
    }
}

/// <summary>
/// Exposes time approvals and time entries as the Time Approval data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<TimeApprovalReportDataSource>()
            .AddScoped<ITimeApprovalReportDataSet, TimeApprovalComplianceDataSet>()
            .AddScoped<ITimeApprovalReportDataSet, TimeEntriesDataSet>();
    }
}

/// <summary>
/// Provides the time approval permissions.
/// </summary>
internal sealed class TimeApprovalPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        TimeTrackerPermissions.ApproveTime,
        TimeTrackerPermissions.SubmitTime,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
