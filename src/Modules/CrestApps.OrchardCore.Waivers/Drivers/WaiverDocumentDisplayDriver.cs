using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Waivers.Drivers;

/// <summary>
/// The row of a waiver document in the list, in both admin list layouts, and the general and signing fields of its
/// editor. The rules are the document's handler's, for the editor and recipes alike.
/// </summary>
internal sealed class WaiverDocumentDisplayDriver : DisplayDriver<WaiverDocument>
{
    private static readonly LocalizationSource _signingSource = LocalizationSource.Create<WaiverDocumentDisplayDriver>("Signing");

    internal readonly IStringLocalizer S;

    public WaiverDocumentDisplayDriver(IStringLocalizer<WaiverDocumentDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(WaiverDocument document, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid)
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = document.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return Combine(
            View("WaiverDocument_Fields_SummaryAdmin", document)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("WaiverDocument_Description_SummaryAdmin", document)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("WaiverDocument_Status_SummaryAdmin", document)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("WaiverDocument_Buttons_SummaryAdmin", document).Location("Actions:5"),
            View("WaiverDocument_ActionsMenu_SummaryAdmin", document).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(WaiverDocument document, BuildEditorContext context)
        => Combine(
            Initialize<WaiverDocumentViewModel>("WaiverDocumentGeneral_Edit", model => Populate(model, document))
                .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<WaiverDocumentViewModel>("WaiverDocumentSigning_Edit", model => Populate(model, document))
                .Location(l => l.Zone("Content", "1").Card(_signingSource, "20")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(WaiverDocument document, UpdateEditorContext context)
    {
        var model = new WaiverDocumentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        document.Name = model.Name?.Trim();
        document.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        document.IsActive = model.IsActive;
        document.SignatureMethods = (model.AllowTyped ? WaiverSignatureMethods.Typed : WaiverSignatureMethods.None)
            | (model.AllowDrawn ? WaiverSignatureMethods.Drawn : WaiverSignatureMethods.None)
            | (model.AllowClick ? WaiverSignatureMethods.Click : WaiverSignatureMethods.None);
        document.AskOnlyWhereNeeded = model.AskOnlyWhereNeeded;
        document.AllowSigningOnBehalf = model.AllowSigningOnBehalf;
        document.ResignInterval = new WaiverResignInterval
        {
            Kind = model.IntervalKind,
            Value = model.IntervalKind is WaiverResignIntervalKind.Days or WaiverResignIntervalKind.Months ? model.IntervalValue ?? 0 : 0,
            SeasonStartMonth = model.SeasonStartMonth,
            SeasonStartDay = model.SeasonStartDay,
        };

        return Edit(document, context);
    }

    private static void Populate(WaiverDocumentViewModel model, WaiverDocument document)
    {
        var interval = document.ResignInterval ?? new WaiverResignInterval();

        model.Name = document.Name;
        model.Description = document.Description;
        model.IsActive = document.IsActive;
        model.AllowTyped = document.SignatureMethods.HasFlag(WaiverSignatureMethods.Typed);
        model.AllowDrawn = document.SignatureMethods.HasFlag(WaiverSignatureMethods.Drawn);
        model.AllowClick = document.SignatureMethods.HasFlag(WaiverSignatureMethods.Click);
        model.AskOnlyWhereNeeded = document.AskOnlyWhereNeeded;
        model.AllowSigningOnBehalf = document.AllowSigningOnBehalf;
        model.IntervalKind = interval.Kind;
        model.IntervalValue = interval.Value > 0 ? interval.Value : null;
        model.SeasonStartMonth = interval.SeasonStartMonth;
        model.SeasonStartDay = interval.SeasonStartDay;
    }
}
