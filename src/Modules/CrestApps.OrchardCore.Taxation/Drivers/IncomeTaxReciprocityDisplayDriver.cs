using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.ViewModels;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Drivers;

/// <summary>
/// The rows and the fields of the agreements between states.
/// </summary>
internal sealed class IncomeTaxReciprocityDisplayDriver : DisplayDriver<IncomeTaxReciprocity>
{
    private static readonly LocalizationSource _agreementSource = LocalizationSource.Create<IncomeTaxReciprocityDisplayDriver>("Agreement");

    public override Task<IDisplayResult> DisplayAsync(IncomeTaxReciprocity agreement, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{agreement.Work} {agreement.Home} {agreement.Certificate}".ToLowerInvariant();
        }

        return CombineAsync(
            View("IncomeTaxReciprocity_Fields_SummaryAdmin", agreement)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("IncomeTaxReciprocity_Tags_SummaryAdmin", agreement)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("IncomeTaxReciprocity_Buttons_SummaryAdmin", agreement).Location("Actions:5"),
            View("IncomeTaxReciprocity_ActionsMenu_SummaryAdmin", agreement).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(IncomeTaxReciprocity agreement, BuildEditorContext context)
        => Initialize<IncomeTaxReciprocityViewModel>("IncomeTaxReciprocityFields_Edit", model =>
        {
            model.Work = agreement.Work;
            model.Home = agreement.Home;
            model.Certificate = agreement.Certificate;
            model.EffectiveFrom = agreement.EffectiveFrom;
            model.EffectiveTo = agreement.EffectiveTo;
        }).Location(l => l.Zone("Content", "1").Card(_agreementSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxReciprocity agreement, UpdateEditorContext context)
    {
        var model = new IncomeTaxReciprocityViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        agreement.Work = model.Work;
        agreement.Home = model.Home;
        agreement.Certificate = model.Certificate;
        agreement.EffectiveFrom = model.EffectiveFrom;
        agreement.EffectiveTo = model.EffectiveTo;

        return Edit(agreement, context);
    }
}
