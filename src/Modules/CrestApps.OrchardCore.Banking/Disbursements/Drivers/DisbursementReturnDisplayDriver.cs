using CrestApps.OrchardCore.Banking.Disbursements.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.Disbursements.Drivers;

/// <summary>
/// The form that records why the bank returned a payment.
/// </summary>
internal sealed class DisbursementReturnDisplayDriver : DisplayDriver<DisbursementReturnViewModel>
{
    private static readonly LocalizationSource _reasonSource = LocalizationSource.Create<DisbursementReturnDisplayDriver>("What the bank said");

    public override IDisplayResult Edit(DisbursementReturnViewModel source, BuildEditorContext context)
        => Initialize<DisbursementReturnViewModel>("DisbursementReturn_Edit", model =>
        {
            model.Code = source.Code;
            model.Reason = source.Reason;
        }).Location(l => l.Zone("Content", "1").Card(_reasonSource, "10"));

    protected override void BuildPrefix(DisbursementReturnViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
