using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// What the rows of all the lists of the Theme Designer share.
/// </summary>
internal static class ThemeDesignerRows
{
    /// <summary>
    /// Makes a row a list item, rendered by <c>ThemeDesignerRow.SummaryAdmin.cshtml</c> in the List layout.
    /// </summary>
    public static void PrepareRow(this BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid) ||
            context.Shape is not Shape row)
        {
            return;
        }

        row.Classes.Add("item");

        // The Grid layout puts the zones of the row in its columns instead.
        if (context.DisplayType == OrchardCoreConstants.DisplayType.SummaryAdmin)
        {
            row.Metadata.Alternates.Add("ThemeDesignerRow_SummaryAdmin");
        }
    }
}
