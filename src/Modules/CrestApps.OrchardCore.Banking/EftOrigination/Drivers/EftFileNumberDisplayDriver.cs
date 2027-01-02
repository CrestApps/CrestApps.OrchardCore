using CrestApps.OrchardCore.Banking.EftOrigination.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Drivers;

/// <summary>
/// The form that corrects the number of an originator's next file.
/// </summary>
internal sealed class EftFileNumberDisplayDriver : DisplayDriver<EftFileNumberViewModel>
{
    private static readonly LocalizationSource _numberSource = LocalizationSource.Create<EftFileNumberDisplayDriver>("File numbers");

    public override IDisplayResult Edit(EftFileNumberViewModel source, BuildEditorContext context)
        => Initialize<EftFileNumberViewModel>("EftFileNumber_Edit", model =>
        {
            model.NextNumber = source.NextNumber;
            model.LastNumber = source.LastNumber;
        }).Location(l => l.Zone("Content", "1").Card(_numberSource, "10"));

    protected override void BuildPrefix(EftFileNumberViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
