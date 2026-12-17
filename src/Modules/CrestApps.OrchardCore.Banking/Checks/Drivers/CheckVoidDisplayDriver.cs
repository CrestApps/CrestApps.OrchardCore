using CrestApps.OrchardCore.Banking.Checks.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.Checks.Drivers;

/// <summary>
/// The fields of the page that voids a check: the date and why. The page posts them under their own names, which the
/// action reads as parameters.
/// </summary>
internal sealed class CheckVoidDisplayDriver : DisplayDriver<CheckVoidViewModel>
{
    private static readonly LocalizationSource _voidSource = LocalizationSource.Create<CheckVoidDisplayDriver>("Void");

    internal readonly IStringLocalizer S;

    public CheckVoidDisplayDriver(IStringLocalizer<CheckVoidDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(CheckVoidViewModel source, BuildEditorContext context)
        => Initialize<CheckVoidViewModel>("CheckVoid_Edit", model =>
        {
            model.Check = source.Check;
            model.VoidedOn = source.VoidedOn;
            model.Reason = source.Reason;
        }).Location(l => l.Zone("Content", "1").Card(_voidSource, "10"));

    protected override void BuildPrefix(CheckVoidViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
