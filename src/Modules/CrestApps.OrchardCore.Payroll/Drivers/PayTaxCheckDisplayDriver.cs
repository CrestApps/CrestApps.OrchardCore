using CrestApps.OrchardCore.Payroll.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// Shows a pay whose taxes differ as a row of the missing taxes page.
/// </summary>
internal sealed class PayTaxCheckDisplayDriver : DisplayDriver<PayTaxCheck>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(PayTaxCheck check, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("PayTaxCheck_Fields_SummaryAdmin", check)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("PayTaxCheck_Tags_SummaryAdmin", check)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("PayTaxCheck_Buttons_SummaryAdmin", check).Location("Actions:5"));
    }
}
