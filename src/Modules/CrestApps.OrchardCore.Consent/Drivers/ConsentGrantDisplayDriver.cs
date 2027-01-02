using CrestApps.OrchardCore.Consent.Grants;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Consent.Drivers;

/// <summary>
/// The row of a consent in the admin list.
/// </summary>
internal sealed class ConsentGrantDisplayDriver : DisplayDriver<ConsentGrant>
{
    public override IDisplayResult Display(ConsentGrant grant, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return Combine(
            View("ConsentGrant_Fields_SummaryAdmin", grant)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Address:1"),
            View("ConsentGrant_Scope_SummaryAdmin", grant)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Scope:1"),
            View("ConsentGrant_State_SummaryAdmin", grant)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "State:5"),
            View("ConsentGrant_Dates_SummaryAdmin", grant)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Dates:5"),
            View("ConsentGrant_Buttons_SummaryAdmin", grant).Location("Actions:5"));
    }
}
