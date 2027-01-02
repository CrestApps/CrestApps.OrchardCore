using CrestApps.OrchardCore.OutboundRules.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Edits the statement that a lawyer reviewed rules.
/// </summary>
internal sealed class OutboundReviewDisplayDriver : DisplayDriver<OutboundReviewViewModel>
{
    private static readonly LocalizationSource _reviewSource = LocalizationSource.Create<OutboundReviewDisplayDriver>("Review");

    /// <inheritdoc/>
    public override IDisplayResult Edit(OutboundReviewViewModel model, BuildEditorContext context)
        => View("OutboundReview_Edit", model)
            .Location(l => l.Zone("Content", "1").Card(_reviewSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(OutboundReviewViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        model.Places ??= [];

        return Edit(model, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(OutboundReviewViewModel model, string htmlFieldPrefix)
        => Prefix = string.Empty;
}
