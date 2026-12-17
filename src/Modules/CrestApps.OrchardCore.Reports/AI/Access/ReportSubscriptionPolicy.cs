using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Subscriptions;
using CrestApps.OrchardCore.Reports.Subscriptions.Models;
using CrestApps.OrchardCore.Reports.Subscriptions.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Reports.AI.Access;

/// <summary>
/// Checks what saving or sending a report subscription needs, as its editor does: the permission to manage subscriptions,
/// the permission of the report that is emailed, and the one to export it when a file is attached.
/// </summary>
internal sealed class ReportSubscriptionPolicy : AIToolPermissionPolicy
{
    private readonly IReportSubscriptionStore _subscriptions;
    private readonly IReportManager _reportManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportSubscriptionPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="subscriptions">The report subscriptions.</param>
    /// <param name="reportManager">The built-in reports.</param>
    public ReportSubscriptionPolicy(
        IAuthorizationService authorizationService,
        IReportSubscriptionStore subscriptions,
        IReportManager reportManager)
        : base(authorizationService)
    {
        _subscriptions = subscriptions;
        _reportManager = reportManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => ReportSubscriptionPermissions.ManageReportSubscriptions;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var id = ReportsAIToolBase.ReadString(context.Arguments, "id");
        var subscription = id is null ? null : await _subscriptions.FindByIdAsync(id, cancellationToken);
        var isSaving = context.ToolName == SaveReportSubscriptionTool.TheName;
        var reportName = (isSaving ? ReportsAIToolBase.ReadString(context.Arguments, "report") : null) ?? subscription?.ReportName;

        // Whoever manages subscriptions can list them all, so the tool itself says that a subscription or a report is missing.
        if ((id is not null && subscription is null) || string.IsNullOrEmpty(reportName) || _reportManager.GetDescriptor(reportName) is not { } report)
        {
            return AIToolAccessDecision.Allow();
        }

        if (!await AuthorizationService.AuthorizeAsync(context.User, report.Permission))
        {
            return AIToolAccessDecision.Refuse($"Nothing was done: the current user may not open the report '{reportName}', so they may not email it. Use listReports to find the reports they may open.");
        }

        var attachesFile = isSaving
            ? AttachesFile(context, subscription)
            : !string.IsNullOrWhiteSpace(subscription?.AttachmentFormat);

        return !attachesFile || report.ExportPermission is null || await AuthorizationService.AuthorizeAsync(context.User, report.ExportPermission)
            ? AIToolAccessDecision.Allow(subscription)
            : AIToolAccessDecision.Refuse($"Nothing was done: the current user may not export the report '{reportName}', so no file can be attached. A subscription saved with attachmentFormat none is emailed without one.");
    }

    // Reads the argument over the stored value, as the tool does: a value that is empty or none attaches nothing.
    private static bool AttachesFile(AIToolAccessContext context, ReportSubscription subscription)
    {
        var format = ReportsAIToolBase.Has(context.Arguments, "attachmentFormat")
            ? ReportsAIToolBase.ReadString(context.Arguments, "attachmentFormat")
            : subscription?.AttachmentFormat;

        return !string.IsNullOrWhiteSpace(format) && !string.Equals(format, "none", StringComparison.OrdinalIgnoreCase);
    }
}
