using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Inventory.AI;

/// <summary>
/// Lists purchase orders as Commerce › Purchase orders does (<see cref="IPurchaseOrderStore.PageAsync"/>): the open
/// ones by default, or one status, or all, searched by the start of a number or a supplier's name, newest first.
/// </summary>
internal sealed class ListPurchaseOrdersTool : PurchaseOrderAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listPurchaseOrders";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "search": {
          "type": "string",
          "description": "Words to find, in any order: the start of a purchase order number or of the SKU of a line, or a word of the supplier's name or of the title of a line. Each word has to match, so 'copy paper Atlas' finds the orders for copy paper from Atlas."
        },
        "status": {
          "type": "string",
          "enum": ["open", "draft", "ordered", "partiallyReceived", "received", "canceled", "all"],
          "description": "Which purchase orders: open (the default: not received or canceled yet), one status, or all."
        },
        "page": {
          "type": "integer",
          "description": "The page, from 1."
        },
        "pageSize": {
          "type": "integer",
          "description": "Purchase orders per page: 20 by default, at most 50."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists purchase orders with number, supplier, status, location, expected date, units ordered and received, and total; filters by number, supplier, what is on it, and status, with paging.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var status = ReadString(arguments, "status") ?? "open";
        var query = new PurchaseOrderQuery();

        if (string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            query.All = true;
        }
        else if (Statuses.TryGetValue(status, out var chosen))
        {
            query.Status = chosen;
        }
        else if (!string.Equals(status, "open", StringComparison.OrdinalIgnoreCase))
        {
            return "Nothing was listed: status must be open, draft, ordered, partiallyReceived, received, canceled or all.";
        }

        var (page, pageSize) = ReadPaging(arguments);
        var store = services.GetRequiredService<IPurchaseOrderStore>();
        var ((total, orders), note) = await ClosestSearch.RunAsync(ReadString(arguments, "search"), words =>
        {
            query.Search = words;

            return store.PageAsync(query, (page - 1) * pageSize, pageSize, cancellationToken);
        }, found => found.Item1);
        var locations = await services.GetRequiredService<IInventoryLocationService>().GetLocationsAsync();
        var items = new List<object>();

        foreach (var order in orders)
        {
            items.Add(await SummarizeAsync(services, order, locations));
        }

        return Json(new
        {
            items,
            total,
            note,
            page,
            pageSize,
            truncated = total > page * pageSize,
        });
    }
}
