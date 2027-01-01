using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.TaxBandits.Drivers;

/// <summary>
/// Lists on the page of the year's Forms W-2 the states that get copies, and where those stand.
/// </summary>
internal sealed class TaxBanditsStateCopiesDisplayDriver : DisplayDriver<PayrollFiling>
{
    private readonly TaxBanditsStateCopiesReader _copies;

    public TaxBanditsStateCopiesDisplayDriver(TaxBanditsStateCopiesReader copies)
    {
        _copies = copies;
    }

    public override IDisplayResult Display(PayrollFiling filing, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin || TaxBanditsForms.StatesOf(filing).Count == 0)
        {
            return null;
        }

        return Initialize<TaxBanditsStateCopiesViewModel>("TaxBanditsStateCopies_DetailAdmin", async model =>
        {
            model.FilingId = filing.ItemId;
            model.States = await _copies.ReadAsync(filing);
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:10");
    }
}
