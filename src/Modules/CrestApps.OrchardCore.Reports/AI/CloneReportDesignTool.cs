using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Copies a designed report into a new report owned by the caller, as the report list's Clone action does
/// (<see cref="ReportDesignCopy"/>): the caller must be able to open the report and to design reports of their own.
/// Sharing and share links are not copied.
/// </summary>
internal sealed class CloneReportDesignTool : ReportsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cloneReportDesign";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The id of the designed report to copy, from listReports."
        },
        "title": {
          "type": "string",
          "description": "The copy's title. Default: the report's title followed by (copy)."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Copies a designed report into a new report the user owns, with its query, visuals and options; it is shared with nobody. Use it to start a new report from one that exists.";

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

        var designService = services.GetRequiredService<ReportDesignService>();
        var design = await designService.FindAsync(id);

        if (design is null)
        {
            return ReportToolCatalog.NotFoundMessage(id);
        }

        if (!await ReportToolCatalog.CanViewAsync(services, user, design) ||
            !await IsAuthorizedAsync(services, user, ReportDesignerPermissions.ManageOwnReportDesigns))
        {
            return NotAllowedMessage;
        }

        var title = ReadString(arguments, "title") ?? string.Format(CultureInfo.InvariantCulture, "{0} (copy)", design.DisplayText);
        var result = await designService.SaveAsync(ReportDesignCopy.Create(design, title), null, user, canSharePublicly: false);

        if (!result.Saved)
        {
            return Json(new
            {
                cloned = false,
                error = "The report could not be copied.",
                errors = result.Errors,
            });
        }

        ReportToolScopeChanges.Get(services).Record(result.Id);

        return Json(new
        {
            cloned = true,
            id = result.Id,
            title = result.Design?.DisplayText ?? title,
            copiedFrom = design.ItemId,
            builder = GetRoutePath(services, "ReportDesignerEdit", new { id = result.Id }),
            warnings = result.Warnings.Count > 0 ? result.Warnings : null,
            note = "The copy is owned by the user and shared with nobody.",
        });
    }
}
