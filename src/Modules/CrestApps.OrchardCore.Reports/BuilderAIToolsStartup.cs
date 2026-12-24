using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Reports.AI;
using CrestApps.OrchardCore.Reports.AI.Access;
using CrestApps.OrchardCore.Reports.Designer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reports;

/// <summary>
/// Registers the Report Builder's AI tools whenever the Orchard Core AI Agent feature is on: finding and querying data sets, saving,
/// sharing, restoring and deleting designed reports, their share links, report views and report groups. Sharing,
/// share links and deletions ask for approval.
/// </summary>
[Feature(ReportsConstants.BuilderFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class BuilderAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuilderAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BuilderAIToolsStartup(IStringLocalizer<BuilderAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<ReportToolScopeChanges>();

        services.AddCoreAITool<ListReportDataSetsTool>(ListReportDataSetsTool.TheName)
            .WithTitle(S["List report data sets"])
            .WithDescription(S["Lists the data sources and the data sets the user may read (orders, customers, content types, users, saved views, connected data sets and so on), optionally for one data source or matching a text. Use it to find where the data for a question lives."])
            .WithCategory(S["Report builder"])
            .AsRead()
            .RequirePermission(ReportDesignerPermissions.ManageOwnReportDesigns)
            .Selectable();

        services.AddCoreAITool<GetReportDataSetSchemaTool>(GetReportDataSetSchemaTool.TheName)
            .WithTitle(S["Get report data set schema"])
            .WithDescription(S["Returns the fields of one data set with their names, types, groups, descriptions and the data sets they reference, and the formula functions available for calculated fields. Use it before writing a query so the field names are exact."])
            .WithCategory(S["Report builder"])
            .AsRead()
            .RequirePermission(ReportDesignerPermissions.ManageOwnReportDesigns)
            .Selectable();

        services.AddCoreAITool<QueryReportDataTool>(QueryReportDataTool.TheName)
            .WithTitle(S["Query report data"])
            .WithDescription(S["Runs an ad hoc query over one or more data sets with the user's own access, with joins, filters, grouping by a field or by year, quarter, month, week or day, aggregates (count, sum, average, min, max, median), sorting and a limit, and returns rows. Use it when no existing report answers the question; nothing is saved."])
            .WithCategory(S["Report builder"])
            .AsRead()
            .RequirePermission(ReportDesignerPermissions.ManageOwnReportDesigns)
            .Selectable();

        services.AddCoreAITool<SaveReportDesignTool>(SaveReportDesignTool.TheName)
            .WithTitle(S["Save report design"])
            .WithDescription(S["Creates and publishes a designed report, or publishes a change to an existing one by ID, from a definition with its query, visuals, group, export and admin menu options. Returns the planner's errors and warnings; it does not change who the report is shared with. Test the query with queryReportData first."])
            .WithCategory(S["Report builder"])
            .AsWrite()
            .RequirePolicy<ChangeReportDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<ShareReportDesignTool>(ShareReportDesignTool.TheName)
            .WithTitle(S["Share report design"])
            .WithDescription(S["Sets the users and roles a designed report is shared with. The people it is shared with see the report's data with its owner's access."])
            .WithCategory(S["Report builder"])
            .AsSecurity()
            .RequirePolicy<ChangeReportDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<RestoreReportDesignVersionTool>(RestoreReportDesignVersionTool.TheName)
            .WithTitle(S["Restore report design version"])
            .WithDescription(S["Restores an earlier saved version of a designed report. Use getReport with versions to find the version number."])
            .WithCategory(S["Report builder"])
            .AsWrite()
            .RequirePolicy<ChangeReportDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<DeleteReportDesignTool>(DeleteReportDesignTool.TheName)
            .WithTitle(S["Delete report design"])
            .WithDescription(S["Deletes a designed report with its drafts and versions, or an unpublished draft that was never published. People it was shared with lose it."])
            .WithCategory(S["Report builder"])
            .AsDestructive()
            .RequirePolicy<ChangeReportDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<SetReportShareLinkTool>(SetReportShareLinkTool.TheName)
            .WithTitle(S["Set report share link"])
            .WithDescription(S["Creates or revokes a link that opens a designed report for named recipients. create takes the recipients, an expiry in days, an optional maximum number of uses, whether export is allowed and a note, and emails the link to the recipients; the link itself is never returned, since it holds a secret token. revoke takes the link ID from getReport with share links and stops the link from working."])
            .WithCategory(S["Report builder"])
            .AsSecurity()
            .RequirePolicy<ChangeReportDesignPolicy>()
            .Selectable();

        services.AddCoreAITool<ListReportViewsTool>(ListReportViewsTool.TheName)
            .WithTitle(S["List report views"])
            .WithDescription(S["Lists the saved report views (reusable queries that reports read as data sets) with owner, refresh interval and snapshot state, or one view by ID with its query and the reports that use it."])
            .WithCategory(S["Report builder"])
            .AsRead()
            .RequirePolicy<ReportViewPolicy>()
            .Selectable();

        services.AddCoreAITool<SaveReportViewTool>(SaveReportViewTool.TheName)
            .WithTitle(S["Save report view"])
            .WithDescription(S["Creates a report view from a query, or updates one by ID, with an optional refresh interval for its stored snapshot. Returns the planner's errors and warnings."])
            .WithCategory(S["Report builder"])
            .AsWrite()
            .RequirePolicy<ReportViewPolicy>()
            .Selectable();

        services.AddCoreAITool<DeleteReportViewTool>(DeleteReportViewTool.TheName)
            .WithTitle(S["Delete report view"])
            .WithDescription(S["Deletes a report view. Reports and other views that read it stop working, so check its usages first."])
            .WithCategory(S["Report builder"])
            .AsDestructive()
            .RequirePolicy<ReportViewPolicy>()
            .Selectable();

        services.AddCoreAITool<ListReportGroupsTool>(ListReportGroupsTool.TheName)
            .WithTitle(S["List report groups"])
            .WithDescription(S["Lists the report groups as a tree with the number of groups and reports in each."])
            .WithCategory(S["Report builder"])
            .AsRead()
            .RequirePermission(ReportDesignerPermissions.ManageReportGroups)
            .Selectable();

        services.AddCoreAITool<SaveReportGroupTool>(SaveReportGroupTool.TheName)
            .WithTitle(S["Save report group"])
            .WithDescription(S["Creates a report group under a parent, or renames, moves or reorders one by ID."])
            .WithCategory(S["Report builder"])
            .AsWrite()
            .RequirePermission(ReportDesignerPermissions.ManageReportGroups)
            .Selectable();

        services.AddCoreAITool<DeleteReportGroupTool>(DeleteReportGroupTool.TheName)
            .WithTitle(S["Delete report group"])
            .WithDescription(S["Deletes a report group. Check what it contains first; the service refuses or reports what blocks the deletion."])
            .WithCategory(S["Report builder"])
            .AsDestructive()
            .RequirePermission(ReportDesignerPermissions.ManageReportGroups)
            .Selectable();
    }
}
