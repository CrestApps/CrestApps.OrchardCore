using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The form that imports the bank's file of returns and notices of change.
/// </summary>
internal sealed class AchReturnsImportDisplayDriver : DisplayDriver<AchReturnsImportViewModel>
{
    private static readonly LocalizationSource _fileSource = LocalizationSource.Create<AchReturnsImportDisplayDriver>("The bank's file");

    public override IDisplayResult Edit(AchReturnsImportViewModel source, BuildEditorContext context)
        => Initialize<AchReturnsImportViewModel>("AchReturnsImport_Edit", model =>
        {
            model.Text = source.Text;
            model.ApplyNotices = source.ApplyNotices;
            model.CanApplyNotices = source.CanApplyNotices;
        }).Location(l => l.Zone("Content", "1").Card(_fileSource, "10"));

    protected override void BuildPrefix(AchReturnsImportViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
