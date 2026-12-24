using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

internal sealed class OmnichannelDispositionDisplayDriver : DisplayDriver<OmnichannelDisposition>
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelDispositionDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OmnichannelDispositionDisplayDriver(
        IStringLocalizer<OmnichannelCampaignDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(OmnichannelDisposition disposition, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = disposition.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("OmnichannelDisposition_Fields_SummaryAdmin", disposition)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("OmnichannelDisposition_Buttons_SummaryAdmin", disposition)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Actions:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Actions:5"),
            View("OmnichannelDisposition_DefaultTags_SummaryAdmin", disposition)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Outcome:5"),
            View("OmnichannelDisposition_DefaultMeta_SummaryAdmin", disposition)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }

    public override IDisplayResult Edit(OmnichannelDisposition disposition, BuildEditorContext context)
    {
        return Initialize<OmnichannelDispositionViewModel>("OmnichannelDispositionFields_Edit", model =>
        {
            model.IsNew = context.IsNew;
            model.Name = disposition.Name;
            model.Description = disposition.Description;
            model.Outcome = disposition.Outcome;
        }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "1"));
    }

    public override async Task<IDisplayResult> UpdateAsync(OmnichannelDisposition disposition, UpdateEditorContext context)
    {
        var model = new OmnichannelDispositionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);


        var name = model.Name?.Trim();

        if (context.IsNew)
        {
            disposition.Name = name;
        }

        disposition.Description = model.Description?.Trim();
        disposition.Outcome = Enum.IsDefined(model.Outcome) ? model.Outcome : DispositionOutcome.None;

        return Edit(disposition, context);
    }
}
