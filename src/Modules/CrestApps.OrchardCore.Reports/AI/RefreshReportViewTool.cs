using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Refreshes the stored rows of a scheduled report view now, as the Report Views page's Refresh button does
/// (<see cref="ReportViewSnapshotRefresher"/>): it needs the permission that changes every view, which a view's owner
/// holds on it.
/// </summary>
internal sealed class RefreshReportViewTool : ReportsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "refreshReportView";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The id of the view, from listReportViews."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Refreshes the stored rows of a report view that refreshes on a schedule, now, and gives the row count or the error. A view that runs live stores no rows.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = ReadString(arguments, "id");

        if (id is null)
        {
            return "Give the view's id in id. Call listReportViews to find it.";
        }

        var view = await services.GetRequiredService<ReportDesignService>().FindViewAsync(id);

        if (view is null)
        {
            return $"There is no report view with the id '{id}'. Call listReportViews to find it.";
        }

        if (!await IsAuthorizedAsync(services, user, ReportDesignerPermissions.ManageAllReportDesigns, view))
        {
            return NotAllowedMessage;
        }

        var result = await services.GetRequiredService<ReportViewSnapshotRefresher>().RefreshAsync(view, onlyWhenDue: false, cancellationToken);
        var error = result.Status switch
        {
            ReportViewRefreshStatus.NotScheduled => "The view runs live and stores no rows. Give it a refresh schedule with saveReportView first.",
            ReportViewRefreshStatus.Busy => "The view is being refreshed already. Try again in a moment.",
            ReportViewRefreshStatus.Failed => result.Snapshot?.LastError ?? "The view failed to run.",
            ReportViewRefreshStatus.NotFound => "The view no longer exists.",
            _ => null,
        };

        return Json(new
        {
            id = view.ItemId,
            name = view.DisplayText,
            refreshed = result.Status == ReportViewRefreshStatus.Refreshed,
            status = result.Status.ToString(),
            rowCount = result.Snapshot?.RowCount ?? 0,
            refreshedAt = await ToLocalAsync(services, result.Snapshot?.RefreshedUtc),
            error,
            note = result.Status == ReportViewRefreshStatus.Failed ? "The view's previous rows were kept." : null,
        });
    }
}
