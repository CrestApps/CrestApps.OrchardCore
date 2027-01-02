using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Reports.AI;
using CrestApps.OrchardCore.Reports.AI.Access;
using CrestApps.OrchardCore.Reports.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reports;

/// <summary>
/// Registers the report subscription AI tools whenever the Orchard Core AI Agent feature is on. Saving, sending and deleting ask for
/// approval, because a subscription emails report data to the addresses it lists.
/// </summary>
[Feature(ReportsConstants.SubscriptionsFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SubscriptionsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionsAIToolsStartup(IStringLocalizer<SubscriptionsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListReportSubscriptionsTool>(ListReportSubscriptionsTool.TheName)
            .WithTitle(S["List report subscriptions"])
            .WithDescription(S["Lists the scheduled report emails with their report, frequency, recipients, attachment format, enabled state, next run, last run and last error, with optional search and paging."])
            .WithCategory(S["Reports"])
            .AsRead()
            .RequirePermission(ReportSubscriptionPermissions.ManageReportSubscriptions)
            .Selectable();

        services.AddCoreAITool<SaveReportSubscriptionTool>(SaveReportSubscriptionTool.TheName)
            .WithTitle(S["Save report subscription"])
            .WithDescription(S["Creates a schedule that emails a built-in report daily, weekly or monthly to up to 50 addresses, or updates one by ID, including enabling or disabling it. The report is emailed for the period before each run; it needs the 'Email' feature to be configured."])
            .WithCategory(S["Reports"])
            .AsExternal()
            .RequirePolicy<ReportSubscriptionPolicy>()
            .Selectable();

        services.AddCoreAITool<SendReportSubscriptionTool>(SendReportSubscriptionTool.TheName)
            .WithTitle(S["Send report subscription"])
            .WithDescription(S["Emails a subscription's report to its recipients now, for the period before now, without changing its schedule. Returns the error when the email could not be sent."])
            .WithCategory(S["Reports"])
            .AsExternal()
            .RequirePolicy<ReportSubscriptionPolicy>()
            .Selectable();

        services.AddAIToolCallDescriber<ReportSubscriptionCallDescriber>(SaveReportSubscriptionTool.TheName, SendReportSubscriptionTool.TheName);

        services.AddCoreAITool<DeleteReportSubscriptionTool>(DeleteReportSubscriptionTool.TheName)
            .WithTitle(S["Delete report subscription"])
            .WithDescription(S["Deletes a report subscription so its report is no longer emailed."])
            .WithCategory(S["Reports"])
            .AsDestructive()
            .RequirePermission(ReportSubscriptionPermissions.ManageReportSubscriptions)
            .Selectable();
    }
}
