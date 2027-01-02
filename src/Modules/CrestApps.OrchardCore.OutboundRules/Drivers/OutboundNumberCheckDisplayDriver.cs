using CrestApps.OrchardCore.OutboundRules.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// Edits the check of a number.
/// </summary>
internal sealed class OutboundNumberCheckDisplayDriver : DisplayDriver<OutboundNumberCheckViewModel>
{
    private static readonly LocalizationSource _contactSource = LocalizationSource.Create<OutboundNumberCheckDisplayDriver>("Contact");

    /// <inheritdoc/>
    public override IDisplayResult Edit(OutboundNumberCheckViewModel model, BuildEditorContext context)
        => View("OutboundNumberCheck_Edit", model)
            .Location(l => l.Zone("Content", "1").Card(_contactSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(OutboundNumberCheckViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        return Edit(model, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(OutboundNumberCheckViewModel model, string htmlFieldPrefix)
        => Prefix = string.Empty;
}
