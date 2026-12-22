using CrestApps.OrchardCore.Banking.BankDebits.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Drivers;

/// <summary>
/// Shows the form that makes a bank file of the waiting debits.
/// </summary>
internal sealed class BankDebitFileDisplayDriver : DisplayDriver<BankDebitFileViewModel>
{
    private static readonly LocalizationSource _fileSource = LocalizationSource.Create<BankDebitFileDisplayDriver>("The bank file");

    /// <inheritdoc />
    public override IDisplayResult Edit(BankDebitFileViewModel source, BuildEditorContext context)
        => Initialize<BankDebitFileViewModel>("BankDebitFile_Edit", model =>
        {
            model.OriginatorId = source.OriginatorId;
            model.EffectiveDate = source.EffectiveDate;
            model.OriginatorOptions = source.OriginatorOptions;
        }).Location(l => l.Zone("Content", "1").Card(_fileSource, "10"));

    /// <inheritdoc />
    protected override void BuildPrefix(BankDebitFileViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
