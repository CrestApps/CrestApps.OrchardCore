using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Throws away the unpublished changes a designed report has in the Report Builder, as the builder's Discard button does
/// (<see cref="ReportDesignHistoryService.DiscardDraftAsync"/>): the published report stays as it is. A report that was
/// never published is only its draft, so discarding deletes it, as the builder does. It needs the permission that
/// changes the report, and it can't be undone.
/// </summary>
internal sealed class DiscardReportDesignDraftTool : ReportsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "discardReportDesignDraft";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The id of the designed report, from listReports."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Throws away the unpublished changes a designed report has in the Report Builder; the published report stays as it is. A report that was never published is deleted. Cannot be undone; say whose changes they are first (getReport shows them).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = ReadString(arguments, "id");

        if (id is null)
        {
            return "Give the report's id in id. Call listReports to find it.";
        }

        var changes = ReportToolScopeChanges.Get(services);

        if (changes.WasChanged(id))
        {
            return ReportToolScopeChanges.ChangedMessage(id);
        }

        var history = services.GetRequiredService<ReportDesignHistoryService>();
        var design = await services.GetRequiredService<ReportDesignService>().FindAsync(id);

        if (design is null)
        {
            var unpublished = await history.FindUnpublishedAsync(id);

            if (unpublished is null)
            {
                return ReportToolCatalog.NotFoundMessage(id);
            }

            if (!await ReportToolCatalog.CanManageAsync(services, user, unpublished.Design))
            {
                return NotAllowedMessage;
            }

            var deleted = await history.DeleteUnpublishedAsync(id, unpublished.Revision, force: false, user);
            var deleteFailure = await ReportDesignPublishing.DescribeFailureAsync(services, deleted);

            if (deleteFailure is not null)
            {
                return deleteFailure;
            }

            changes.Record(id);

            return Json(new
            {
                discarded = true,
                deleted = true,
                id,
                title = unpublished.Design?.DisplayText,
                note = "The report was never published, so discarding its draft deleted it.",
            });
        }

        if (!await ReportToolCatalog.CanManageAsync(services, user, design))
        {
            return NotAllowedMessage;
        }

        var workingCopy = await history.GetWorkingCopyAsync(design);

        if (!workingCopy.HasDraft)
        {
            return Json(new
            {
                discarded = false,
                id,
                title = design.DisplayText,
                note = "The report has no unpublished changes; nothing was discarded.",
            });
        }

        var result = await history.DiscardDraftAsync(design, workingCopy.Revision, force: false, user);
        var failure = await ReportDesignPublishing.DescribeFailureAsync(services, result);

        if (failure is not null)
        {
            return failure;
        }

        changes.Record(id);

        return Json(new
        {
            discarded = true,
            id,
            title = design.DisplayText,
            changesBy = workingCopy.ModifiedByName,
            changedAt = await ToLocalAsync(services, workingCopy.ModifiedUtc),
            note = "The unpublished changes were thrown away; the published report is unchanged.",
        });
    }
}
