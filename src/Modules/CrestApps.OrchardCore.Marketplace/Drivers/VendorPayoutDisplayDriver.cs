using CrestApps.OrchardCore.Marketplace.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Marketplace.Drivers;

/// <summary>
/// Renders a payout as a row of the list of a vendor's payouts, in both of its layouts (List and Grid).
/// </summary>
internal sealed class VendorPayoutDisplayDriver : DisplayDriver<VendorPayout>
{
    public override IDisplayResult Display(VendorPayout payout, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return Combine(
            View("VendorPayout_Fields_SummaryAdmin", payout)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Order:1"),
            View("VendorPayout_Status_SummaryAdmin", payout)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            View("VendorPayout_Amount_SummaryAdmin", payout)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Amount:1"),
            View("VendorPayout_Created_SummaryAdmin", payout)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Created:1"),
            View("VendorPayout_Description_SummaryAdmin", payout)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Order:5"));
    }
}
