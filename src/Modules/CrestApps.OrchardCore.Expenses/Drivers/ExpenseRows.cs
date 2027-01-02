using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// The row zones every Expenses catalog list shares.
/// </summary>
internal static class ExpenseRows
{
    public static void Mark(BuildDisplayContext context, string filterValue)
    {
        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (filterValue ?? string.Empty).ToLowerInvariant();
        }
    }

    public static bool IsRow(BuildDisplayContext context)
        => context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid;
}
