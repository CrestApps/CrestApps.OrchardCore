using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The form where a person chooses the payment a return is about.
/// </summary>
internal sealed class AchReturnPaymentDisplayDriver : DisplayDriver<AchReturnPaymentViewModel>
{
    private static readonly LocalizationSource _paymentSource = LocalizationSource.Create<AchReturnPaymentDisplayDriver>("The payment that came back");

    public override IDisplayResult Edit(AchReturnPaymentViewModel source, BuildEditorContext context)
        => Initialize<AchReturnPaymentViewModel>("AchReturnPayment_Edit", model =>
        {
            model.Item = source.Item;
            model.OwnerId = source.OwnerId;
            model.Payments = source.Payments;
        }).Location(l => l.Zone("Content", "1").Card(_paymentSource, "10"));

    protected override void BuildPrefix(AchReturnPaymentViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
