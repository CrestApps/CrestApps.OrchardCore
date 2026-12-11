using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Designer.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Creates and publishes a designed report, or publishes a change to one, through the same service as the designer's
/// Publish, which keeps a version and checks the query against the data sources with the caller's access. Creating a
/// report needs the permission that designs reports; changing one needs the permission that changes it, with the report
/// as the resource. It never changes who the report is shared with: a change starts from the stored report, sharing
/// included, and only <c>shareReportDesign</c> changes sharing.
/// </summary>
public sealed class SaveReportDesignTool : ReportsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveReportDesign";

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The id of the designed report to change, from listReports. Leave it out to create a report."
        },
        "title": {
          "type": "string",
          "description": "The report's title. Required to create a report."
        },
        "description": {
          "type": "string",
          "description": "The text shown above the report."
        },
        "group": {
          "type": "string",
          "description": "The path of an existing report group, such as 'Sales' or 'Sales / Regional', from listReportGroups. Give an empty text for no group; leave it out to keep the report's group."
        },
        "query": {{ReportQuerySchema.Query}},
        "visuals": {
          "type": "array",
          "description": "The visuals in display order; they replace the report's visuals. Keep each visual's id from getReport: the settings you leave out of a visual are kept for the same id. A new report without visuals gets one table of every column.",
          "items": {
            "type": "object",
            "properties": {
              "id": { "type": "string", "description": "A short identifier of the visual." },
              "type": { "type": "string", "enum": ["Table", "Chart", "Metrics", "Pivot"], "description": "The kind of visual." },
              "title": { "type": "string", "description": "The visual's title." },
              "width": { "type": "integer", "minimum": 1, "maximum": 12, "description": "Its width in twelfths of the page, 12 by default." },
              "chartType": { "type": "string", "enum": ["Line", "Bar", "Doughnut", "Pie", "Area", "HorizontalBar"], "description": "For a chart: its kind." },
              "categoryColumnId": { "type": "string", "description": "For a chart or a pivot: the column id along the axis or down the rows." },
              "seriesColumnId": { "type": "string", "description": "For a chart or a pivot: the column id that splits the values into series or columns." },
              "valueColumnIds": { "type": "array", "items": { "type": "string" }, "description": "For a chart, metrics or a pivot: the column ids of the measures shown." },
              "columnIds": { "type": "array", "items": { "type": "string" }, "description": "For a table: the column ids shown, all by default." },
              "showTotals": { "type": "boolean", "description": "For a table or a pivot: whether to show totals." },
              "showSubtotals": { "type": "boolean", "description": "For a table of a grouped report: whether to show a subtotal row after each group of its leading dimensions." },
              "allowSorting": { "type": "boolean", "description": "For a table: whether the people who run the report may sort it by clicking a column header." },
              "stacked": { "type": "boolean", "description": "For a chart: whether series are stacked." },
              "showLegend": { "type": "boolean", "description": "For a chart: whether to show the legend." },
              "containerId": { "type": ["string", "null"], "description": "The id of the container (from containers) the visual is shown in; null to show it on its own." },
              "queryId": { "type": ["string", "null"], "description": "The id of the named query (from queries) whose result the visual shows; null for the main query." },
              "action": {
                "type": ["object", "null"],
                "description": "What clicking the visual does: columnId, the column whose value is clicked, and targets [{ visualId, field }], the visuals filtered by that value. Null when clicking does nothing."
              },
              "referenceLines": {
                "type": "array",
                "description": "For a chart: lines drawn across its values.",
                "items": {
                  "type": "object",
                  "properties": {
                    "columnId": { "type": "string", "description": "The value column the line is computed from or drawn against." },
                    "kind": { "type": "string", "enum": ["Average", "Median", "Constant"], "description": "The line's kind." },
                    "value": { "type": "number", "description": "For Constant: the value, such as a target." },
                    "label": { "type": "string", "description": "The line's label." }
                  },
                  "required": ["kind"],
                  "additionalProperties": false
                }
              }
            },
            "required": ["type"],
            "additionalProperties": false
          }
        },
        "showInAdminMenu": {
          "type": "boolean",
          "description": "Whether the report has its own item under Reports in the admin menu."
        },
        "allowExport": {
          "type": "boolean",
          "description": "Whether the people the report is shared with may export it. True for a new report."
        },
        "runOnRequest": {
          "type": "boolean",
          "description": "Whether the report waits for the person to set its filters and press Run, instead of running when it opens."
        },
        "containers": {
          "type": "array",
          "description": "The containers that group visuals (a visual names one with containerId); they replace the report's containers, kept by id.",
          "items": {
            "type": "object",
            "properties": {
              "id": { "type": "string", "description": "A short identifier of the container." },
              "title": { "type": "string", "description": "The container's title." },
              "width": { "type": "integer", "minimum": 1, "maximum": 12, "description": "Its width in twelfths of the page, 12 by default." },
              "height": { "type": "integer", "minimum": 0, "description": "Its height in pixels; 0 to fit its visuals." }
            },
            "required": ["id"],
            "additionalProperties": false
          }
        },
        "queries": {
          "type": "array",
          "description": "More queries besides the main one, each shown by the visuals that name it with queryId; they replace the report's named queries, kept by id, and each query's columns and filters by their ids.",
          "items": {
            "type": "object",
            "properties": {
              "id": { "type": "string", "description": "A short identifier of the query." },
              "name": { "type": "string", "description": "The query's name." },
              "query": {{ReportQuerySchema.Query}}
            },
            "required": ["id", "query"],
            "additionalProperties": false
          }
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates and publishes a designed report, or publishes a change to an existing one by id, from a definition with its query, named queries, visuals, containers, group, export, run-on-request and admin menu options. Settings left out of a column, filter or visual with a stored id are kept. Returns the planner's errors and warnings; it does not change who the report is shared with. Test the query with queryReportData first.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var designService = services.GetRequiredService<ReportDesignService>();
        var changes = ReportToolScopeChanges.Get(services);
        var id = ReadString(arguments, "id");
        ReportDesign existing = null;
        long revision = 0;

        if (id is not null)
        {
            if (changes.WasChanged(id))
            {
                return ReportToolScopeChanges.ChangedMessage(id);
            }

            existing = await designService.FindAsync(id);

            if (existing is null)
            {
                var draft = await services.GetRequiredService<ReportDesignHistoryService>().FindUnpublishedAsync(id);

                return draft is not null && await ReportToolCatalog.CanManageAsync(services, user, draft.Design)
                    ? "This report was never published. Publish it in the Report Builder first."
                    : ReportToolCatalog.NotFoundMessage(id);
            }

            if (!await ReportToolCatalog.CanManageAsync(services, user, existing))
            {
                return NotAllowedMessage;
            }

            string problem;
            (revision, problem) = await ReportDesignPublishing.GetRevisionAsync(services, existing);

            if (problem is not null)
            {
                return problem;
            }
        }
        else if (!await IsAuthorizedAsync(services, user, ReportDesignerPermissions.ManageOwnReportDesigns))
        {
            return NotAllowedMessage;
        }

        // A change starts from the stored report, so what is not given, sharing included, stays as it is.
        var incoming = existing?.Clone() ?? new ReportDesign
        {
            AllowExport = true,
        };

        if (ReadString(arguments, "title") is { } title)
        {
            incoming.DisplayText = title;
        }

        if (Has(arguments, "description"))
        {
            incoming.Description = ReadString(arguments, "description");
        }

        if (Has(arguments, "group"))
        {
            var (groupId, groupProblem) = await ResolveGroupAsync(services, ReadString(arguments, "group"));

            if (groupProblem is not null)
            {
                return groupProblem;
            }

            incoming.GroupId = groupId;
        }

        if (Has(arguments, "query") || existing is null)
        {
            var queryProblem = ReportQuerySchema.TryRead(ReportDesignMerge.MergeQuery(ReadJson(arguments, "query"), existing?.Query), out var query);

            if (queryProblem is not null)
            {
                return queryProblem;
            }

            incoming.Query = query;
        }

        if (ReportDesignMerge.MergeList(ReadJson(arguments, "visuals"), existing?.Visuals) is { ValueKind: JsonValueKind.Array } visuals)
        {
            try
            {
                incoming.Visuals = visuals.Deserialize<List<ReportVisualDefinition>>(ReportDesignerJson.Options) ?? [];
            }
            catch (JsonException exception)
            {
                return $"The visuals could not be read: {exception.Message}";
            }

            for (var index = 0; index < incoming.Visuals.Count; index++)
            {
                if (incoming.Visuals[index] is { } visual && string.IsNullOrWhiteSpace(visual.Id))
                {
                    visual.Id = "v" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }
        else if (existing is null)
        {
            // As the designer starts a new report: one table with totals.
            incoming.Visuals =
            [
                new ReportVisualDefinition
                {
                    Id = "table",
                    Type = ReportVisualType.Table,
                    ShowTotals = true,
                },
            ];
        }

        if (ReportDesignMerge.MergeList(ReadJson(arguments, "containers"), existing?.Containers) is { ValueKind: JsonValueKind.Array } containers)
        {
            try
            {
                incoming.Containers = containers.Deserialize<List<ReportContainerDefinition>>(ReportDesignerJson.Options) ?? [];
            }
            catch (JsonException exception)
            {
                return $"The containers could not be read: {exception.Message}";
            }
        }

        if (ReportDesignMerge.MergeNamedQueries(ReadJson(arguments, "queries"), existing?.Queries) is { ValueKind: JsonValueKind.Array } namedQueries)
        {
            var queries = new List<ReportNamedQuery>();

            foreach (var item in namedQueries.EnumerateArray())
            {
                var queryId = Text(item, "id");
                var queryProblem = ReportQuerySchema.TryRead(item.ValueKind == JsonValueKind.Object && item.TryGetProperty("query", out var named) ? named : null, out var query);

                if (queryProblem is not null)
                {
                    return $"The named query '{queryId ?? Text(item, "name")}': {queryProblem}";
                }

                queries.Add(new ReportNamedQuery
                {
                    Id = queryId,
                    Name = Text(item, "name"),
                    Query = query,
                });
            }

            incoming.Queries = queries;
        }

        if (ReadBool(arguments, "runOnRequest") is { } runOnRequest)
        {
            incoming.RunOnRequest = runOnRequest;
        }

        if (ReadBool(arguments, "showInAdminMenu") is { } showInAdminMenu)
        {
            incoming.ShowInAdminMenu = showInAdminMenu;
        }

        if (ReadBool(arguments, "allowExport") is { } allowExport)
        {
            incoming.AllowExport = allowExport;
        }

        if (string.IsNullOrWhiteSpace(incoming.DisplayText))
        {
            return "Give the report's title in title.";
        }

        var canSharePublicly = await IsAuthorizedAsync(services, user, ReportDesignerPermissions.ShareReportsPublicly);
        var published = await services.GetRequiredService<ReportDesignHistoryService>().PublishAsync(incoming, existing, revision, force: false, user, canSharePublicly);
        var failure = await ReportDesignPublishing.DescribeFailureAsync(services, published);

        if (failure is not null)
        {
            return failure;
        }

        var result = published.Save;

        if (result is null || !result.Saved)
        {
            return Json(new
            {
                saved = false,
                errors = result?.Errors ?? [],
            });
        }

        changes.Record(result.Id);

        return Json(new
        {
            saved = true,
            created = existing is null,
            id = result.Id,
            title = result.Design?.DisplayText ?? incoming.DisplayText,
            versionNumber = published.VersionNumber,
            runUrl = GetRoutePath(services, "ReportDesignsRun", new { id = result.Id }),
            warnings = result.Warnings.Count > 0 ? result.Warnings : null,
            note = result.Warnings.Count > 0
                ? "The report was published with problems; it shows them when it runs until they are fixed."
                : null,
            sharing = existing is null
                ? "The report is not shared with anybody yet."
                : "Who the report is shared with did not change.",
        });
    }

    private static string Text(JsonElement item, string name)
        => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? value.ToString()
            : null;

    // Finds an existing group by its path. The tool never creates a group here: the report service reads the cached
    // groups, so a group created in the same message would be dropped from the report.
    private static async Task<(string GroupId, string Problem)> ResolveGroupAsync(IServiceProvider services, string path)
    {
        var names = ReportGroupService.SplitPath(path);

        if (names.Count == 0)
        {
            return (null, null);
        }

        var tree = await services.GetRequiredService<ReportGroupService>().GetTreeAsync();
        string parentId = null;

        foreach (var name in names)
        {
            var match = tree.GetChildren(parentId)
                .FirstOrDefault(group => string.Equals(group.DisplayText, name, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                return (null, $"There is no report group '{path}'. Call listReportGroups to find it, or create it with saveReportGroup and save the report in your next reply.");
            }

            parentId = match.ItemId;
        }

        if (ReportToolScopeChanges.Get(services).WasChanged(parentId))
        {
            return (null, $"The report group '{path}' was created earlier in this message. Save the report in your next reply, once the group is saved.");
        }

        return (parentId, null);
    }
}
