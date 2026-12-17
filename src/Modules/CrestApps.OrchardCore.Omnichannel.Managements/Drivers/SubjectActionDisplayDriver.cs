using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

internal sealed class SubjectActionDisplayDriver : DisplayDriver<SubjectAction>
{
    private static readonly LocalizationSource _dispositionSource = LocalizationSource.Create<SubjectActionDisplayDriver>("Disposition");
    private static readonly LocalizationSource _communicationPreferencesSource = LocalizationSource.Create<SubjectActionDisplayDriver>("Communication preferences");

    private readonly ICatalog<OmnichannelDisposition> _dispositionsCatalog;

    internal readonly IStringLocalizer S;

    public SubjectActionDisplayDriver(
        ICatalog<OmnichannelDisposition> dispositionsCatalog,
        IStringLocalizer<SubjectActionDisplayDriver> stringLocalizer)
    {
        _dispositionsCatalog = dispositionsCatalog;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(SubjectAction action, BuildEditorContext context)
    {
        return Combine(
            Initialize<SubjectActionViewModel>("SubjectActionFields_Edit", async model => await PopulateAsync(model, action))
                .Location(l => l.Zone("Content", "1").Card(_dispositionSource, "10")),
            Initialize<SubjectActionViewModel>("SubjectActionCommunicationPreferences_Edit", async model => await PopulateAsync(model, action))
                .Location(l => l.Zone("Content", "100").Card(_communicationPreferencesSource, "90")));
    }

    public override async Task<IDisplayResult> UpdateAsync(SubjectAction action, UpdateEditorContext context)
    {
        var model = new SubjectActionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);


        action.DispositionId = model.DispositionId;
        action.DispositionGuidance = string.IsNullOrWhiteSpace(model.DispositionGuidance)
            ? null
            : model.DispositionGuidance.Trim();

        if (model.ShowCommunicationPreferences)
        {
            action.SetDoNotCall = model.SetDoNotCall;
            action.SetDoNotSms = model.SetDoNotSms;
            action.SetDoNotEmail = model.SetDoNotEmail;
        }
        else
        {
            action.SetDoNotCall = null;
            action.SetDoNotSms = null;
            action.SetDoNotEmail = null;
        }

        return await EditAsync(action, context);
    }

    private async Task PopulateAsync(SubjectActionViewModel model, SubjectAction action)
    {
        model.DispositionId = action.DispositionId;
        model.DispositionGuidance = action.DispositionGuidance;
        model.ShowCommunicationPreferences =
            action.SetDoNotCall.HasValue ||
            action.SetDoNotSms.HasValue ||
            action.SetDoNotEmail.HasValue;
        model.SetDoNotCall = action.SetDoNotCall;
        model.SetDoNotSms = action.SetDoNotSms;
        model.SetDoNotEmail = action.SetDoNotEmail;

        var dispositions = await _dispositionsCatalog.GetAllAsync();

        model.DispositionDescriptions = dispositions
            .Where(d => !string.IsNullOrWhiteSpace(d.Description))
            .ToDictionary(d => d.ItemId, d => d.Description, StringComparer.OrdinalIgnoreCase);

        model.Dispositions = dispositions
            .Select(d => new SelectListItem
            {
                Text = d.Name,
                Value = d.ItemId,
                Selected = string.Equals(d.ItemId, action.DispositionId, StringComparison.OrdinalIgnoreCase),
            })
            .OrderBy(x => x.Text);
    }
}
