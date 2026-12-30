using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// Adds the remittance's figures to the actions of the CRA's and Revenu Québec's liability periods.
/// </summary>
internal sealed class CanadaRemittanceDisplayDriver : DisplayDriver<TaxLiabilityPeriod>
{
    public override IDisplayResult Display(TaxLiabilityPeriod period, BuildDisplayContext context)
        => context.DisplayType is (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid) && CanadaRemittances.Has(period)
            ? View("TaxLiabilityPeriod_CanadaRemittance_SummaryAdmin", period).Location("Actions:4")
            : null;
}
