using CrestApps.Core.AI.Mcp.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

/// <summary>
/// The row of a remote tool on the tools page of an MCP connection, in the List and Grid layouts of the admin list.
/// </summary>
internal sealed class McpToolPinChangeDisplayDriver : DisplayDriver<McpToolPinChange>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(McpToolPinChange change, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = change.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("McpToolPinChange_Checkbox_SummaryAdmin", change)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("McpToolPinChange_Fields_SummaryAdmin", change)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("McpToolPinChange_State_SummaryAdmin", change)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "State:5"),
            View("McpToolPinChange_Description_SummaryAdmin", change)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"));
    }
}
