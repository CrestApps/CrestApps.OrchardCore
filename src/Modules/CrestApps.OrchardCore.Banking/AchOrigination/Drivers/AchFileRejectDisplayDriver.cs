using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The form that records why a file was rejected or not sent.
/// </summary>
internal sealed class AchFileRejectDisplayDriver : DisplayDriver<AchFileRejectViewModel>
{
    private static readonly LocalizationSource _reasonSource = LocalizationSource.Create<AchFileRejectDisplayDriver>("What happened");

    public override IDisplayResult Edit(AchFileRejectViewModel source, BuildEditorContext context)
        => Initialize<AchFileRejectViewModel>("AchFileReject_Edit", model =>
        {
            model.File = source.File;
            model.Reason = source.Reason;
            model.NotProcessed = source.NotProcessed;
        }).Location(l => l.Zone("Content", "1").Card(_reasonSource, "10"));

    protected override void BuildPrefix(AchFileRejectViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
