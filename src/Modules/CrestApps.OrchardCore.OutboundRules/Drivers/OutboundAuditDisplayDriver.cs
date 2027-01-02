using CrestApps.OrchardCore.OutboundRules.Core.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Shows a check of past decisions as a row of the list.
/// </summary>
internal sealed class OutboundAuditDisplayDriver : DisplayDriver<OutboundAudit>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(OutboundAudit model, BuildDisplayContext context)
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
            View("OutboundAudit_Fields_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Period:1"),
            View("OutboundAudit_State_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "State:1"),
            View("OutboundAudit_Scope_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Scope:1"),
            View("OutboundAudit_Time_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Time:1"),
            View("OutboundAudit_Buttons_SummaryAdmin", model).Location("Actions:5"));
    }
}
