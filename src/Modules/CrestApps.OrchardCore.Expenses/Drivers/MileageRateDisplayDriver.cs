using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// Shows a mileage rate in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class MileageRateDisplayDriver : DisplayDriver<MileageRate>
{
    private static readonly LocalizationSource _mileageRateSource = LocalizationSource.Create<MileageRateDisplayDriver>("Mileage rate");

    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MileageRateDisplayDriver"/> class.
    /// </summary>
    public MileageRateDisplayDriver(ILocalClock localClock, IStringLocalizer<MileageRateDisplayDriver> stringLocalizer)
    {
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(MileageRate rate, BuildDisplayContext context)
    {
        if (!ExpenseRows.IsRow(context))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        ExpenseRows.Mark(context, rate.Name);

        return CombineAsync(
            View("MileageRate_Fields_SummaryAdmin", rate)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MileageRate_Tags_SummaryAdmin", rate)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ExpenseCatalog_Buttons_SummaryAdmin", rate.ItemId).Location("Actions:5"),
            View("ExpenseCatalog_ActionsMenu_SummaryAdmin", rate.ItemId).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(MileageRate rate, BuildEditorContext context)
        => Initialize<MileageRateViewModel>("MileageRateFields_Edit", async model =>
        {
            model.Name = rate.Name;
            model.EffectiveFrom = rate.EffectiveFrom == default ? DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime) : rate.EffectiveFrom;
            model.RatePerUnit = rate.RatePerUnit;
            model.Unit = rate.Unit;
            model.Currency = rate.Currency;
        }).Location(l => l.Zone("Content", "1").Card(_mileageRateSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(MileageRate rate, UpdateEditorContext context)
    {
        var model = new MileageRateViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        rate.Name = model.Name?.Trim();
        rate.EffectiveFrom = model.EffectiveFrom;
        rate.RatePerUnit = model.RatePerUnit;
        rate.Unit = model.Unit;
        rate.Currency = model.Currency;

        return Edit(rate, context);
    }
}
