using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.DncRegistry.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DncRegistry.AI;

/// <summary>
/// Returns a local do-not-call list import's rejected rows, with each row's text from the stored upload and why it was
/// rejected, as the page's Download Errors file does. The rows are paged; a long row is cut short.
/// </summary>
internal sealed class GetLocalDncListImportErrorsTool : DncToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getLocalDncListImportErrors";

    /// <summary>
    /// The longest row text the tool returns.
    /// </summary>
    internal const int MaxValueLength = 300;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "The list whose rejected rows to return, by id (see listLocalDncLists)."
        },
        "page": {
          "type": "integer",
          "minimum": 1,
          "description": "The page to return, from 1."
        },
        "pageSize": {
          "type": "integer",
          "minimum": 1,
          "maximum": 50,
          "description": "Rows per page, 20 when not given, at most 50."
        }
      },
      "required": ["listId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns a local do-not-call list import's rejected rows: the row number, the row's text from the uploaded file and why it was rejected, paged.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => DncRegistryPermissions.ManageDncRegistrySettings;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(Arguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var listId = arguments.GetString("listId");

        if (listId is null)
        {
            return "Nothing was read: give the listId.";
        }

        var list = await services.GetRequiredService<ILocalDncListManager>().FindByIdAsync(listId, cancellationToken);

        if (list is null)
        {
            return $"Nothing was read: no local do-not-call list has the id '{listId}'. Use listLocalDncLists to find it.";
        }

        var total = list.ErrorMessages?.Count ?? 0;

        if (total == 0)
        {
            return $"The list '{list.Name}' has no rejected rows.";
        }

        var (page, pageSize) = arguments.GetPaging();
        var (rows, hasValues) = await services.GetRequiredService<LocalDncListRejectedRows>().ReadAsync(list, (page - 1) * pageSize, pageSize, cancellationToken);

        return Json(new
        {
            list = new
            {
                id = list.ListId,
                name = list.Name,
                countryCode = list.CountryCode,
                status = list.Status.ToString(),
            },
            items = rows.Select(row => new
            {
                row = row.Row,
                value = Shorten(row.Value),
                reason = row.Reason,
            }),
            total,
            page,
            pageSize,
            truncated = page * pageSize < total,
            note = hasValues
                ? null
                : "The uploaded file is no longer kept, so only the row numbers and reasons are known.",
        });
    }

    private static string Shorten(string value)
        => value is { Length: > MaxValueLength }
            ? value[..MaxValueLength] + "…"
            : value;
}
