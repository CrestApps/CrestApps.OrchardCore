using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Reports.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reports;

/// <summary>
/// Adds the Reports Agent while the Reports and AI features are on. The subscription tools join when Report
/// Subscriptions is on, and the data set and query tools when the Report Builder is on.
/// </summary>
[Feature(ReportsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "reports-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Reports Agent"];
            agent.Description = S["Works with the site's reports: finds the report that answers a question, describes its filters, runs it for a period and returns its numbers and tables, exports it as CSV, Excel or PDF, and lists, creates, changes, sends and deletes the scheduled report emails. When no report fits, it looks up the data sets and runs an ad hoc query over them. Hand it any job about reports, report numbers, report exports or scheduled report emails. Pass the report name, the period, the filter values, the export format and the email addresses the user gave."];
            agent.Instructions = """
                You work with the site's reports and the scheduled report emails.
                - Find the report with listReports and read its filters, allowed values and export formats with getReport before you run or export it.
                - Use runReport to answer a question from a report, and exportReport only when the user wants a file.
                - When no report answers the question, find the data with listReportDataSets, get the exact field names with getReportDataSetSchema, then run queryReportData; nothing is saved.
                - Read a subscription with listReportSubscriptions before you change, send or delete it. Subscriptions email built-in reports only, and saveReportSubscription and sendReportSubscription send report data to the addresses listed, so use only the addresses the job gives.
                """;

            agent.AddTools(
                ListReportsTool.TheName,
                GetReportTool.TheName,
                RunReportTool.TheName,
                ExportReportTool.TheName,
                ListReportSubscriptionsTool.TheName,
                SaveReportSubscriptionTool.TheName,
                SendReportSubscriptionTool.TheName,
                DeleteReportSubscriptionTool.TheName,
                ListReportDataSetsTool.TheName,
                GetReportDataSetSchemaTool.TheName,
                QueryReportDataTool.TheName);
        });
    }
}

/// <summary>
/// Adds the Report Builder Agent while the Report Builder and AI features are on.
/// </summary>
[Feature(ReportsConstants.BuilderFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class BuilderAIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "report-builder-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuilderAIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BuilderAIAgentStartup(IStringLocalizer<BuilderAIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Report Builder Agent"];
            agent.Description = S["Works with the reports people design in the Report Builder: finds data sets and their fields, tests queries, creates, changes, copies, restores and deletes designed reports, throws away a report's unpublished changes, shares them with users and roles or by emailed links, and manages the saved report views, refreshes their stored rows, and the report groups. Hand it any job about building, copying or changing a report, report designs and their drafts, report views, report groups or sharing a report. Pass the report name or id, the data and columns wanted, the filters, grouping and charts, the group, and the users, roles or recipients to share with."];
            agent.Instructions = """
                You work with the Report Builder's designed reports, report views and report groups.
                - Find the data with listReportDataSets, get the exact field names with getReportDataSetSchema, and test the query with queryReportData before saveReportDesign or saveReportView.
                - Read a designed report with getReport, with its full definition, before you change it. saveReportDesign publishes the change and returns the planner's errors and warnings to fix; it does not change who the report is shared with.
                - When a report has unpublished changes in the builder, saveReportDesign and restoreReportDesignVersion refuse. discardReportDesignDraft throws those changes away and can't be undone, so use it only when the job asks; say whose changes they were.
                - cloneReportDesign copies a report into a new one the user owns, shared with nobody; use it to start from a report that exists.
                - getReport with versions gives the version number restoreReportDesignVersion needs, and with share links the link id setReportShareLink needs to revoke a link.
                - shareReportDesign lets the people it names see the report's data with its owner's access, and setReportShareLink emails a link to the recipients; share only with the people the job names.
                - refreshReportView refreshes a scheduled view's stored rows now and gives the row count or the error.
                - Before you delete a view, check what reads it with listReportViews; before you delete a group, check what it contains with listReportGroups.
                """;

            agent.AddTools(
                ListReportDataSetsTool.TheName,
                GetReportDataSetSchemaTool.TheName,
                QueryReportDataTool.TheName,
                ListReportsTool.TheName,
                GetReportTool.TheName,
                RunReportTool.TheName,
                SaveReportDesignTool.TheName,
                CloneReportDesignTool.TheName,
                DiscardReportDesignDraftTool.TheName,
                RestoreReportDesignVersionTool.TheName,
                DeleteReportDesignTool.TheName,
                ShareReportDesignTool.TheName,
                SetReportShareLinkTool.TheName,
                ListReportViewsTool.TheName,
                SaveReportViewTool.TheName,
                RefreshReportViewTool.TheName,
                DeleteReportViewTool.TheName,
                ListReportGroupsTool.TheName,
                SaveReportGroupTool.TheName,
                DeleteReportGroupTool.TheName);
        });
    }
}
