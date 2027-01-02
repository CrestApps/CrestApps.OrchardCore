using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.TaxBandits.Drivers;

/// <summary>
/// Lists on the page of the year's Forms W-2 or 1099-NEC the states that get copies, and where those stand.
/// </summary>
internal sealed class TaxBanditsStateCopiesDisplayDriver : DisplayDriver<PayrollFiling>
{
    private readonly TaxBanditsStateCopiesReader _copies;

    public TaxBanditsStateCopiesDisplayDriver(TaxBanditsStateCopiesReader copies)
    {
        _copies = copies;
    }

    public override async Task<IDisplayResult> DisplayAsync(PayrollFiling filing, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin)
        {
            return null;
        }

        var states = await _copies.ReadAsync(filing);

        if (states.Count == 0)
        {
            return null;
        }

        return Initialize<TaxBanditsStateCopiesViewModel>("TaxBanditsStateCopies_DetailAdmin", model =>
        {
            model.FilingId = filing.ItemId;
            model.IsCorrection = !string.IsNullOrEmpty(filing.AmendsId);
            model.IsContractors = TaxBanditsForms.IsContractors(filing);
            model.States = states;
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:10");
    }
}
