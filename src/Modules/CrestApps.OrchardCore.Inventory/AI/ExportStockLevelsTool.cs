using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Inventory.AI;

/// <summary>
/// Returns the link of the Inventory page's Export button (<c>InventoryExport</c>), which downloads every product and
/// variant counted as CSV in the <see cref="StockCsv"/> format: the same file the page's import, and
/// <c>importStockCounts</c>, read back. The tool builds no file itself; the link checks <c>ViewInventory</c> again when
/// it is opened, as the tool does.
/// </summary>
internal sealed class ExportStockLevelsTool : InventoryAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "exportStockLevels";

    /// <summary>
    /// The name of the Inventory page's export route.
    /// </summary>
    public const string ExportRouteName = "InventoryExport";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns a download link for the stock CSV (one line per product or variant counted, with SKU, title, ids and units on hand, held and available), in the same format importStockCounts reads.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => InventoryPermissions.ViewInventory;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var linkGenerator = services.GetService<LinkGenerator>();
        string link = null;

        if (httpContext is not null && linkGenerator is not null)
        {
            try
            {
                link = linkGenerator.GetPathByRouteValues(httpContext, ExportRouteName, new RouteValueDictionary { ["area"] = InventoryConstants.Features.Inventory });
            }
            catch (InvalidOperationException)
            {
                link = null;
            }
        }

        if (link is null)
        {
            return "Nothing was exported: the download link can only be made during a visit to the site. Use Export on the Inventory page.";
        }

        var (count, _) = await services.GetRequiredService<IStockItemStore>().PageAsync(new StockItemQuery(), 0, 1, cancellationToken);

        return Json(new
        {
            downloadUrl = link,
            items = count,
            columns = new[] { StockCsv.Sku, StockCsv.Title, StockCsv.ContentItemId, StockCsv.VariantId, StockCsv.OnHand, StockCsv.Reserved, StockCsv.Available, StockCsv.LowStockThreshold },
            message = $"The link downloads {count} stock items as CSV. To set counts back, change {StockCsv.OnHand} and import the file on the Inventory page, or pass its rows (SKU or content item id and variant id, and units on hand) to importStockCounts; the other columns are only for reading.",
        });
    }
}
