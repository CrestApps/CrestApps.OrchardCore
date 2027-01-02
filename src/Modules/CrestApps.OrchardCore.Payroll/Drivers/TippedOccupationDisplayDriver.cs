using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows and the fields of the occupations whose tips qualify.
/// </summary>
internal sealed class TippedOccupationDisplayDriver : DisplayDriver<TippedOccupation>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<TippedOccupationDisplayDriver>("Occupation");

    public override Task<IDisplayResult> DisplayAsync(TippedOccupation entry, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{entry.Code} {entry.Title}".ToLowerInvariant();
        }

        return CombineAsync(
            View("TippedOccupation_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("TippedOccupation_Tags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("TippedOccupation_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("TippedOccupation_ActionsMenu_SummaryAdmin", entry).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(TippedOccupation entry, BuildEditorContext context)
        => Initialize<TippedOccupationViewModel>("TippedOccupationFields_Edit", model =>
        {
            model.Code = entry.Code;
            model.Title = entry.Title;
            model.Source = entry.Source;
            model.SourcePage = entry.SourcePage;
        }).Location(l => l.Zone("Content", "1").Card(_cardSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(TippedOccupation entry, UpdateEditorContext context)
    {
        var model = new TippedOccupationViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        entry.Code = model.Code;
        entry.Title = model.Title;
        entry.Source = model.Source;
        entry.SourcePage = model.SourcePage;

        return Edit(entry, context);
    }
}
