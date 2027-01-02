using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Reports.AI.Access;

/// <summary>
/// Checks what listing, describing, running and exporting reports needs, as the report pages do. A built-in report asks
/// for its own permission. A designed report asks for the permission to view it, which its owner and the people and roles
/// it is shared with hold. Listing asks for the permission to open any report at all, and shows only the ones the caller may
/// open.
/// </summary>
internal sealed class OpenReportPolicy : AIToolPermissionPolicy
{
    private static readonly string[] _partsOfTheDesigner = ["definition", "versions", "shareLinks"];

    private readonly IReportManager _reportManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenReportPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="reportManager">The built-in reports.</param>
    public OpenReportPolicy(
        IAuthorizationService authorizationService,
        IReportManager reportManager)
        : base(authorizationService)
    {
        _reportManager = reportManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => ReportDesignerPermissions.ViewAllReportDesigns;

    /// <summary>
    /// Determines whether a user may pick the tool: they may view every designed report, design their own, or open at
    /// least one built-in report.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, ReportDesignerPermissions.ManageOwnReportDesigns))
        {
            return true;
        }

        foreach (var permission in _reportManager.GetReports().Select(report => report.Permission).DistinctBy(permission => permission.Name))
        {
            if (await AuthorizationService.AuthorizeAsync(user, permission))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var id = context.ToolName == ListReportsTool.TheName
            ? null
            : ReportsAIToolBase.ReadString(context.Arguments, "id");

        if (id is null && !await CanOfferAsync(context.User))
        {
            return AIToolAccessDecision.Refuse("The current user may open no reports of this site.");
        }

        if (context.ToolName == ListReportsTool.TheName)
        {
            return AIToolAccessDecision.Allow(new OpenableReports(await GetOpenableAsync(context)));
        }

        // The tool only asks for the ID that is missing.
        if (id is null)
        {
            return AIToolAccessDecision.Allow();
        }

        if (_reportManager.GetDescriptor(id) is { } report)
        {
            return await CanOpenAsync(context, report)
                ? AIToolAccessDecision.Allow(report)
                : AIToolAccessDecision.Refuse(GetRefusal(context, id));
        }

        // A report changed earlier in the same message can't be read yet: the catalog is refreshed when the scope ends. The
        // tool answers that before it loads anything, so there is nothing to check, and a refusal here would tell the model
        // that the report it just saved does not exist.
        if (ReportToolScopeChanges.Get(context.Services).WasChanged(id))
        {
            return AIToolAccessDecision.Allow();
        }

        return await ReportToolCatalog.FindDesignedAsync(context.Services, id) is { } design && await CanOpenAsync(context, design)
            ? AIToolAccessDecision.Allow(design)
            : AIToolAccessDecision.Refuse(GetRefusal(context, id));
    }

    private async Task<HashSet<string>> GetOpenableAsync(AIToolAccessContext context)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var reports in _reportManager.GetReports().GroupBy(report => report.Permission.Name, StringComparer.Ordinal))
        {
            if (await AuthorizationService.AuthorizeAsync(context.User, reports.First().Permission))
            {
                ids.UnionWith(reports.Select(report => report.Name));
            }
        }

        if (context.Services.GetService<ReportDesignService>() is not { } designService)
        {
            return ids;
        }

        foreach (var design in await designService.GetAllAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(context.User, Permission, design))
            {
                ids.Add(design.ItemId);
            }
        }

        return ids;
    }

    private async Task<bool> CanOpenAsync(AIToolAccessContext context, ReportDescriptor report)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, report.Permission) &&
            (context.ToolName != ExportReportTool.TheName || report.ExportPermission is null || await AuthorizationService.AuthorizeAsync(context.User, report.ExportPermission));
    }

    private async Task<bool> CanOpenAsync(AIToolAccessContext context, ReportDesign design)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission, design))
        {
            return false;
        }

        if (context.ToolName == ExportReportTool.TheName)
        {
            return design.AllowExport || await CanChangeAsync(context, design);
        }

        var parts = ReadPartsOfTheDesigner(context);

        if (parts.Count == 0)
        {
            return true;
        }

        // The definition, the versions and the share links are for the people who may change the report, as in the designer.
        return await CanChangeAsync(context, design) &&
            (!parts.Contains("shareLinks") || await AuthorizationService.AuthorizeAsync(context.User, ReportDesignerPermissions.ShareReportsPublicly));
    }

    private Task<bool> CanChangeAsync(AIToolAccessContext context, ReportDesign design)
    {
        return AuthorizationService.AuthorizeAsync(context.User, ReportDesignerPermissions.ManageAllReportDesigns, design);
    }

    private static List<string> ReadPartsOfTheDesigner(AIToolAccessContext context)
    {
        var include = context.ToolName == GetReportTool.TheName
            ? ReportsAIToolBase.ReadStringList(context.Arguments, "include")
            : null;

        return include is null
            ? []
            : _partsOfTheDesigner.Where(part => include.Contains(part, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    private static string GetRefusal(AIToolAccessContext context, string id)
    {
        if (ReadPartsOfTheDesigner(context).Count > 0)
        {
            return $"The current user may not read these parts of a report with the ID '{id}'. Leave include out to describe the report only, or use listReports to find the right one.";
        }

        return context.ToolName == ExportReportTool.TheName
            ? $"The current user may not export a report with the ID '{id}'. Use listReports to find the right one."
            : $"The current user may not open a report with the ID '{id}'. Use listReports to find the right one.";
    }
}
