using CrestApps.OrchardCore.OutboundRules.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// The row of a contact that a campaign can't reach.
/// </summary>
internal sealed class OutboundPreviewEntryDisplayDriver : DisplayDriver<OutboundPreviewEntry>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(OutboundPreviewEntry model, BuildDisplayContext context)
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
            View("OutboundPreviewEntry_Fields_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Contact:1"),
            View("OutboundPreviewEntry_Outcome_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Outcome:1"),
            View("OutboundPreviewEntry_Reason_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Reason:1"),
            View("OutboundPreviewEntry_Buttons_SummaryAdmin", model).Location("Actions:5"));
    }
}
