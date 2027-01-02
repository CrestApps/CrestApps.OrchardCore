using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Shows a decision as a row of the list.
/// </summary>
internal sealed class OutboundDecisionRecordDisplayDriver : DisplayDriver<OutboundDecisionRecord>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(OutboundDecisionRecord model, BuildDisplayContext context)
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
            View("OutboundDecisionRecord_Fields_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Number:1"),
            View("OutboundDecisionRecord_Outcome_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Outcome:1"),
            View("OutboundDecisionRecord_Contact_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Contact:1"),
            View("OutboundDecisionRecord_Time_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Time:1"),
            View("OutboundDecisionRecord_Buttons_SummaryAdmin", model).Location("Actions:5"));
    }
}
