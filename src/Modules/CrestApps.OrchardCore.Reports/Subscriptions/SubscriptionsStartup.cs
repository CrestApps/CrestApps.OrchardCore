using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Subscriptions.Models;
using CrestApps.OrchardCore.Reports.Subscriptions.Services;
using CrestApps.OrchardCore.Reports.ViewModels;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.Core.Utilities;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Reports.Subscriptions;

/// <summary>
/// Registers report subscriptions: reports emailed on a schedule for the period before.
/// </summary>
[Feature(ReportsConstants.SubscriptionsFeature)]
public sealed class SubscriptionsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<ReportSubscriptionMigrations>()
            .AddIndexProvider<ReportSubscriptionIndexProvider>();
        services.AddScoped<IReportSubscriptionStore, ReportSubscriptionStore>();
        services.AddScoped<ReportSubscriptionService>();
        services.AddScoped<ReportSubscriptionEditor>();

        // A subscription that attaches an export checks the export permission of the person who saved it.
        services.TryAddScoped<ReportOwnerPrincipalResolver>();
        services.AddJob<ReportSubscriptionsJob>(ReportSubscriptionsJob.Name, ReportSubscriptionsJob.Describe)
            .ReplaceBackgroundTask(ReportSubscriptionsJob.Name, "CrestApps.OrchardCore.Reports.Subscriptions.ReportSubscriptionsBackgroundTask");
        services.AddPermissionProvider<ReportSubscriptionPermissionProvider>();
        services.AddNavigationProvider<ReportSubscriptionsAdminMenu>();
        services.AddDisplayDriver<ReportSubscription, ReportSubscriptionDisplayDriver>();
        services.AddDisplayDriver<ReportSubscriptionEditViewModel, ReportSubscriptionEditDisplayDriver>();
    }
}

public static class ReportSubscriptionPermissions
{
    /// <summary>
    /// Adds and changes report subscriptions. Each report also needs its own permission to choose it.
    /// </summary>
    public static readonly Permission ManageReportSubscriptions = new("ManageReportSubscriptions", LocalizationSource.Create("Manage report subscriptions", typeof(ReportSubscriptionPermissions)));
}

internal sealed class ReportSubscriptionPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions = [ReportSubscriptionPermissions.ManageReportSubscriptions];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _allPermissions }];
}

/// <summary>
/// Reports › Subscriptions.
/// </summary>
public sealed class ReportSubscriptionsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public ReportSubscriptionsAdminMenu(IStringLocalizer<ReportSubscriptionsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Reports"], "after.40", reports => reports
                .Add(S["Subscriptions"], "after", subscriptions => subscriptions
                    .AddClass("report-subscriptions")
                    .Id("reportSubscriptions")
                    .Action(nameof(Controllers.ReportSubscriptionsController.Index), typeof(Controllers.ReportSubscriptionsController).ControllerName(), new { area = ReportsConstants.Feature })
                    .Permission(ReportSubscriptionPermissions.ManageReportSubscriptions)
                    .LocalNav()), priority: ReportsConstants.AdminMenuPriority);

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Every five minutes, emails the subscriptions whose time has come, and schedules each one's next.
/// </summary>
public sealed class ReportSubscriptionsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ReportSubscriptions";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ReportSubscriptionsJob>("Report subscriptions");
        job.Description = LocalizationSource.Create<ReportSubscriptionsJob>("Emails scheduled reports for the period before.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<ReportSubscriptionsJob>>();
        using var activity = ReportTelemetry.Start("report.subscription.sweep");
        var sent = 0;
        var notSent = 0;
        var failed = 0;

        try
        {
            var now = serviceProvider.GetRequiredService<IClock>().UtcNow;
            IReadOnlyCollection<ReportSubscription> due = [.. await serviceProvider.GetRequiredService<IReportSubscriptionStore>().ListDueAsync(now, cancellationToken)];

            activity?.SetTag("crestapps.report.subscriptions.due", due.Count);

            if (due.Count == 0)
            {
                run.Skip();

                return;
            }

            foreach (var subscription in due)
            {
                // One subscription that fails never stops the others; it is tried again when it is next due.
                try
                {
                    var wasSent = false;

                    // In a session of its own, so its next time is saved before the next report goes out: a conflict on one
                    // never sends the others again. It is read again: one that was turned off or sent since isn't due.
                    await ScopedWork.RunAsync(serviceProvider, async services =>
                    {
                        if (await services.GetRequiredService<IReportSubscriptionStore>().FindByIdAsync(subscription.ItemId, cancellationToken) is { IsEnabled: true } current && current.NextRunUtc <= now)
                        {
                            // A run is for its scheduled time, so a late one still covers the period it was due for.
                            wasSent = await services.GetRequiredService<ReportSubscriptionService>().SendAsync(current, current.NextRunUtc.Value, reschedule: true, cancellationToken);
                        }
                    });

                    if (wasSent)
                    {
                        sent++;
                    }
                    else
                    {
                        notSent++;
                    }
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    failed++;
                    logger.LogError(ex, "Report subscription '{SubscriptionId}' couldn't be emailed.", subscription.ItemId);
                    run.ReportError(ex);
                }
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            CrestAppsOrchardCoreTelemetry.RecordException(activity, ex);
            logger.LogError(ex, "An error occurred while emailing report subscriptions.");
        }
        finally
        {
            run.AddItems(sent, "sent");
            run.AddItems(notSent, "not_sent");
            run.AddItems(failed, "failed");
            activity?.SetTag("crestapps.report.subscriptions.sent", sent);
            activity?.SetTag("crestapps.report.subscriptions.not_sent", notSent);
            activity?.SetTag("crestapps.report.subscriptions.failed", failed);
        }
    }
}

/// <summary>
/// Renders a subscription as a row of the subscriptions admin list, in both of its layouts (List and Grid).
/// </summary>
internal sealed class ReportSubscriptionDisplayDriver : DisplayDriver<ReportSubscription>
{
    public override IDisplayResult Display(ReportSubscription subscription, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = subscription.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return Combine(
            View("ReportSubscription_Fields_SummaryAdmin", subscription)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ReportSubscription_Description_SummaryAdmin", subscription)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Schedule:1"),
            View("ReportSubscription_Buttons_SummaryAdmin", subscription).Location("Actions:5"));
    }
}
