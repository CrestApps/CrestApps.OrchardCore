using CrestApps.OrchardCore.Banking.BankDebits.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Drivers;

/// <summary>
/// Shows the form that records what a person did about a debit.
/// </summary>
internal sealed class BankDebitReviewDisplayDriver : DisplayDriver<BankDebitReviewViewModel>
{
    private static readonly LocalizationSource _reviewSource = LocalizationSource.Create<BankDebitReviewDisplayDriver>("What you did");

    /// <inheritdoc />
    public override IDisplayResult Edit(BankDebitReviewViewModel source, BuildEditorContext context)
        => Initialize<BankDebitReviewViewModel>("BankDebitReview_Edit", model => model.Note = source.Note)
            .Location(l => l.Zone("Content", "1").Card(_reviewSource, "10"));

    /// <inheritdoc />
    protected override void BuildPrefix(BankDebitReviewViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
