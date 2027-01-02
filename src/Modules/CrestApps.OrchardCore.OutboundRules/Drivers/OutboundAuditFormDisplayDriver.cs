using CrestApps.OrchardCore.OutboundRules.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.OutboundRules.Drivers;

/// <summary>
/// The form that starts a check of past decisions.
/// </summary>
internal sealed class OutboundAuditFormDisplayDriver : DisplayDriver<OutboundAuditFormViewModel>
{
    private static readonly LocalizationSource _decisionsSource = LocalizationSource.Create<OutboundAuditFormDisplayDriver>("Decisions");

    /// <inheritdoc/>
    public override IDisplayResult Edit(OutboundAuditFormViewModel model, BuildEditorContext context)
        => View("OutboundAuditForm_Edit", model)
            .Location(l => l.Zone("Content", "1").Card(_decisionsSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(OutboundAuditFormViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        return Edit(model, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(OutboundAuditFormViewModel model, string htmlFieldPrefix)
        => Prefix = string.Empty;
}
