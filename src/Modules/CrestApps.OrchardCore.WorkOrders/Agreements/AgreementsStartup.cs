using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.WorkOrders.Agreements.Drivers;
using CrestApps.OrchardCore.WorkOrders.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.WorkOrders.Agreements;

/// <summary>
/// The field-service terms of agreements: their visit schedules on the agreement editor, the task that makes their work
/// orders, and their billable labor counted against the agreement's hours.
/// </summary>
[Feature(WorkOrdersConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddServiceAgreementsCore();
        services.AddDataMigration<ServiceAgreementsMigrations>();
        services.AddResumableStep<ServiceAgreementsMoveStep>();
        services.AddDisplayDriver<Agreement, WorkOrderAgreementTermsDisplayDriver>();
        services.AddJob<ServiceAgreementJob>(ServiceAgreementJob.Name, ServiceAgreementJob.Describe)
            .ReplaceBackgroundTask(ServiceAgreementJob.Name, "CrestApps.OrchardCore.WorkOrders.Agreements.ServiceAgreementBackgroundTask");
        services.AddNavigationProvider<AgreementsAdminMenu>();
    }
}

/// <summary>
/// Starts the expiring workflow event of agreements with visits.
/// </summary>
[Feature(WorkOrdersConstants.Features.Agreements)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class AgreementsWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgreementObserver, WorkflowServiceAgreementObserver>();
        services.AddActivity<ServiceAgreementExpiringEvent, ServiceAgreementExpiringEventDisplayDriver>();
    }
}

/// <summary>
/// Makes the work orders of agreements ahead of their visits.
/// </summary>
public sealed class ServiceAgreementJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ServiceAgreement";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ServiceAgreementJob>("Service agreement visits");
        job.Description = LocalizationSource.Create<ServiceAgreementJob>("Makes the work orders of the visits of active agreements ahead of time, once each.");
        job.Schedule = "5 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<CrestApps.OrchardCore.WorkOrders.Core.Services.ServiceAgreementScheduler>().RunAsync(cancellationToken), "created");
    }
}

/// <summary>
/// Adds the agreements to the Field Service menu.
/// </summary>
public sealed class AgreementsAdminMenu : AdminNavigationProvider
{
    internal readonly Microsoft.Extensions.Localization.IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementsAdminMenu(Microsoft.Extensions.Localization.IStringLocalizer<AgreementsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Field service"], fieldService => fieldService
            .Add(S["Service agreements"], S["Service agreements"].PrefixPosition("20"), agreements => agreements
                .Id("serviceAgreements")
                .Action("Index", "Agreements", AgreementsConstants.Features.Agreements)
                .Permission(AgreementsPermissions.ViewAgreements)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
