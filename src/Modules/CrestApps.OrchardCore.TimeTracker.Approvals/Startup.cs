using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.TimeTracker.Approvals.PersonalData;
using CrestApps.OrchardCore.Workforce;
using OrchardCore.BackgroundTasks;
using CrestApps.OrchardCore.TimeTracker.Approvals.Drivers;
using CrestApps.OrchardCore.TimeTracker.Approvals.Migrations;
using CrestApps.OrchardCore.TimeTracker.Approvals.Navigation;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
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
using OrchardCore.Security.Permissions;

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
        services.TryAddScoped<TimeApprovalPeriods>();
        services.TryAddScoped<TimeApprovalTime>();
        services.TryAddScoped<TimeApprovalRequests>();
        services.TryAddScoped<TimeApprovalService>();
        services.TryAddScoped<ITimeApprovalService>(serviceProvider => serviceProvider.GetRequiredService<TimeApprovalService>());
        services.TryAddScoped<ITimeApprovalAccessService, TimeApprovalAccessService>();
        services.AddLazy<ITimeApprovalService>();
        services.AddLazy<ITimeApprovalAccessService>();
        services.AddLazy<IEnumerable<ITimeApprovalApproverSource>>();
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
        services.TryAddScoped<TimeEntryPricer>();
        services.TryAddScoped<TimeEntryBiller>();
        services.TryAddScoped<ITimeEntryPostingService, TimeEntryPostingService>();
        services.AddBillableItemSource(
            TimeEntryPostingService.SourceType,
            LocalizationSource.Create<Startup>("Time"),
            LocalizationSource.Create<Startup>("Time (approved time posted by time approval)"));
        services.AddSingleton<IBackgroundTask, TimeApprovalPostingBackgroundTask>();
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
