using CrestApps.OrchardCore.Invoicing.ViewModels;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// A row of the billing review queue, in both list layouts: its checkbox, what it is and for whom, its state and source,
/// its amount, and its actions.
/// </summary>
public sealed class BillingReviewRowDisplayDriver : DisplayDriver<BillingReviewRow>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(BillingReviewRow row, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{row.Item.Description} {row.Item.PartyName}".ToLowerInvariant();
        }

        return CombineAsync(
            View("BillingReviewRow_Checkbox_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("BillingReviewRow_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("BillingReviewRow_Tags_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("BillingReviewRow_Meta_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Amount:5"),
            View("BillingReviewRow_Buttons_SummaryAdmin", row).Location("Actions:5"),
            View("BillingReviewRow_ActionsMenu_SummaryAdmin", row).Location("ActionsMenu:10"));
    }
}
