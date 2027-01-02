using CrestApps.OrchardCore.OutboundRules.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Shows a decision that would be another one as a row of the list.
/// </summary>
internal sealed class OutboundAuditEntryDisplayDriver : DisplayDriver<OutboundAuditEntry>
{
    /// <inheritdoc/>
    public override IDisplayResult Display(OutboundAuditEntry model, BuildDisplayContext context)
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
            View("OutboundAuditEntry_Fields_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Number:1"),
            View("OutboundAuditEntry_Change_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Change:1"),
            View("OutboundAuditEntry_Time_SummaryAdmin", model)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Time:1"),
            View("OutboundAuditEntry_Buttons_SummaryAdmin", model).Location("Actions:5"));
    }
}
