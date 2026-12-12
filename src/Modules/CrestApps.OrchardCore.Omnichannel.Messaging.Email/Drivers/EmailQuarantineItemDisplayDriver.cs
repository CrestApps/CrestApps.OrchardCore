using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;

/// <summary>
/// Builds the row of an email in the quarantine list, in both admin list layouts.
/// </summary>
internal sealed class EmailQuarantineItemDisplayDriver : DisplayDriver<EmailQuarantineItem>
{
    public override IDisplayResult Display(EmailQuarantineItem item, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = item.Sender ?? string.Empty;
        }

        return Combine(
            View("EmailQuarantineItem_Fields_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Sender:1"),
            View("EmailQuarantineItem_Cause_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Cause:5"),
            View("EmailQuarantineItem_Quarantined_SummaryAdmin", item)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Quarantined:5"),
            View("EmailQuarantineItem_Buttons_SummaryAdmin", item).Location("Actions:5"));
    }
}
