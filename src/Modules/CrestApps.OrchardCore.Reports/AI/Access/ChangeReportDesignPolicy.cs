using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore;

namespace CrestApps.OrchardCore.Reports.AI.Access;

/// <summary>
/// Checks the permission to change the designed report a call names, published or not yet. Share links, and sharing a
/// report with visitors who are not signed in, also need the permission to share reports publicly.
/// </summary>
internal sealed class ChangeReportDesignPolicy : ReportBuilderRecordPolicy<ReportDesign>
{
    private readonly ReportDesignService _designService;
    private readonly ReportDesignHistoryService _historyService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeReportDesignPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="designService">The designed reports.</param>
    /// <param name="historyService">The drafts of the designed reports.</param>
    public ChangeReportDesignPolicy(
        IAuthorizationService authorizationService,
        ReportDesignService designService,
        ReportDesignHistoryService historyService)
        : base(authorizationService)
    {
        _designService = designService;
        _historyService = historyService;
    }

    /// <inheritdoc/>
    protected override async Task<ReportDesign> LoadAsync(string id)
    {
        return await _designService.FindAsync(id) ?? (await _historyService.FindUnpublishedAsync(id))?.Design;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ReportDesign record)
    {
        return await base.IsAuthorizedAsync(context, record) &&
            (!SharesPublicly(context, record) || await AuthorizationService.AuthorizeAsync(context.User, ReportDesignerPermissions.ShareReportsPublicly));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (ReadId(context) is not { } id)
        {
            return "The current user may not build reports.";
        }

        return context.ToolName is SetReportShareLinkTool.TheName or ShareReportDesignTool.TheName
            ? $"The current user may not share a report with the ID '{id}' this way. Share links, and sharing with visitors who are not signed in, also need the permission to share reports publicly. Use listReports to find the right report."
            : $"The current user may not change a report with the ID '{id}'. Use listReports to find the right one.";
    }

    private static bool SharesPublicly(AIToolAccessContext context, ReportDesign design)
    {
        if (context.ToolName != ShareReportDesignTool.TheName)
        {
            return context.ToolName == SetReportShareLinkTool.TheName;
        }

        // A report that is public already stays public, as in the designer.
        return ReportsAIToolBase.ReadStringList(context.Arguments, "roles")?.Contains(OrchardCoreConstants.Roles.Anonymous, StringComparer.OrdinalIgnoreCase) == true &&
            design.SharedRoles?.Contains(OrchardCoreConstants.Roles.Anonymous, StringComparer.OrdinalIgnoreCase) != true;
    }
}
