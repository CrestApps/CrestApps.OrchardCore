using CrestApps.OrchardCore.Consent.StopRequests;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Consent.Drivers;

/// <summary>
/// The row of a possible stop in the admin list.
/// </summary>
internal sealed class StopRequestDisplayDriver : DisplayDriver<StopRequest>
{
    public override IDisplayResult Display(StopRequest request, BuildDisplayContext context)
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
            View("StopRequest_Fields_SummaryAdmin", request)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Address:1"),
            View("StopRequest_Text_SummaryAdmin", request)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Text:1"),
            View("StopRequest_Received_SummaryAdmin", request)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Received:5"),
            View("StopRequest_Buttons_SummaryAdmin", request).Location("Actions:5"));
    }
}
