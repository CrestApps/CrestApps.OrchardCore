using CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Drivers;

/// <summary>
/// The form that records what a person did about a return or a notice.
/// </summary>
internal sealed class AchReturnReviewDisplayDriver : DisplayDriver<AchReturnReviewViewModel>
{
    private static readonly LocalizationSource _reviewSource = LocalizationSource.Create<AchReturnReviewDisplayDriver>("What you did");

    public override IDisplayResult Edit(AchReturnReviewViewModel source, BuildEditorContext context)
        => Initialize<AchReturnReviewViewModel>("AchReturnReview_Edit", model =>
        {
            model.Item = source.Item;
            model.Note = source.Note;
            model.NotReturned = source.NotReturned;
            model.Payments = source.Payments;
        }).Location(l => l.Zone("Content", "1").Card(_reviewSource, "10"));

    protected override void BuildPrefix(AchReturnReviewViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
