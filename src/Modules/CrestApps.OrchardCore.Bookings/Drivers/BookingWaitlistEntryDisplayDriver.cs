using CrestApps.OrchardCore.Bookings.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Bookings.Drivers;

/// <summary>
/// Renders a waitlist entry as a row of the booking waitlist admin list, in both of its layouts (List and Grid).
/// </summary>
internal sealed class BookingWaitlistEntryDisplayDriver : DisplayDriver<BookingWaitlistEntry>
{
    public override IDisplayResult Display(BookingWaitlistEntry entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (entry.CustomerName + " " + entry.CustomerEmail + " " + entry.Title).ToLowerInvariant();
        }

        return Combine(
            View("BookingWaitlistEntry_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("BookingWaitlistEntry_Description_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "When:1"),
            View("BookingWaitlistEntry_Status_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:1"),
            View("BookingWaitlistEntry_Buttons_SummaryAdmin", entry).Location("Actions:5"));
    }
}
