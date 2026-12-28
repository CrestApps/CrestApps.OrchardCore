using CrestApps.OrchardCore.SiteResources.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.SiteResources.Drivers;

/// <summary>
/// The row of a site resource in the admin list.
/// </summary>
internal sealed class SiteResourceDisplayDriver : DisplayDriver<SiteResource>
{
    public override Task<IDisplayResult> DisplayAsync(SiteResource resource, BuildDisplayContext context)
    {
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = resource.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("SiteResource_Fields_SummaryAdmin", resource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("SiteResource_Description_SummaryAdmin", resource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5")
                .RenderWhen(() => Task.FromResult(!string.IsNullOrWhiteSpace(resource.Description))),
            View("SiteResource_DefaultTags_SummaryAdmin", resource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Where:5"),
            View("SiteResource_Buttons_SummaryAdmin", resource).Location("Actions:5"),
            View("SiteResource_DefaultMeta_SummaryAdmin", resource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }
}
