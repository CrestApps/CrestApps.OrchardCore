using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The row of a version in the history of a template or site resource.
/// </summary>
internal sealed class ThemeDesignVersionSummaryDisplayDriver : DisplayDriver<ThemeDesignVersionSummary>
{
    public override Task<IDisplayResult> DisplayAsync(ThemeDesignVersionSummary version, BuildDisplayContext context)
    {
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("ThemeDesignVersionSummary_Fields_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ThemeDesignVersionSummary_DefaultTags_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "What:5"),
            View("ThemeDesignVersionSummary_DefaultMeta_SummaryAdmin", version)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "By:5"),
            View("ThemeDesignVersionSummary_Buttons_SummaryAdmin", version).Location("Actions:5")
        );
    }
}
