using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Drivers;

/// <summary>
/// The row of a payment authorization in the admin list, in both layouts.
/// </summary>
internal sealed class PaymentAuthorizationDisplayDriver : DisplayDriver<PaymentAuthorization>
{
    private readonly PaymentAuthorizationRows _rows;

    public PaymentAuthorizationDisplayDriver(PaymentAuthorizationRows rows)
    {
        _rows = rows;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(PaymentAuthorization authorization, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        var row = await _rows.CreateAsync(authorization);

        return Combine(
            View("PaymentAuthorization_Fields_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Payer:1"),
            View("PaymentAuthorization_Method_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Method:1"),
            View("PaymentAuthorization_Scope_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:2")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Allows:1"),
            View("PaymentAuthorization_Status_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("PaymentAuthorization_Dates_SummaryAdmin", row)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Dates:5"),
            View("PaymentAuthorization_Buttons_SummaryAdmin", row).Location("Actions:5"));
    }
}
