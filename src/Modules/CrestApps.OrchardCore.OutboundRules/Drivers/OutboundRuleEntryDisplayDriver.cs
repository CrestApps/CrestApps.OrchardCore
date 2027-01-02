using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Shows a rule as a row of the list.
/// </summary>
internal sealed class OutboundRuleEntryDisplayDriver : DisplayDriver<OutboundRuleEntry>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(OutboundRuleEntry model, BuildDisplayContext context)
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
            View("OutboundRuleEntry_Fields_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Rule:1"),
            View("OutboundRuleEntry_Place_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Place:1"),
            View("OutboundRuleEntry_State_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "State:1"),
            View("OutboundRuleEntry_Sources_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Rule:5"),
            View("OutboundRuleEntry_Buttons_SummaryAdmin", model).Location("Actions:5"));
    }
}
