using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.ViewModels;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.MailingLists.Drivers;

/// <summary>
/// The <b>Proof of Consent</b> card of <b>Settings</b> → <b>Mailing Lists</b>: how the addresses of the sign-up and
/// confirming requests are kept. A change keeps the addresses members already have the new way, in the background.
/// </summary>
internal sealed class MailingListConsentSettingsDisplayDriver : SiteDisplayDriver<MailingListConsentSettings>
{
    private static readonly LocalizationSource _proofOfConsentSource = LocalizationSource.Create<MailingListConsentSettingsDisplayDriver>("Proof of consent");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ResumableSteps _steps;

    internal readonly IStringLocalizer S;

    public MailingListConsentSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ResumableSteps steps,
        IStringLocalizer<MailingListConsentSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _steps = steps;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => MailingListsConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, MailingListConsentSettings settings, BuildEditorContext context)
        => Initialize<MailingListConsentSettingsViewModel>("MailingListConsentSettings_Edit", model => model.RemoteAddressMode = settings.RemoteAddressMode)
            .Location(l => l.Zone("Content", "1").Card(_proofOfConsentSource, "1"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MailingListsPermissions.ManageMailingListSettings))
            .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, MailingListConsentSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MailingListsPermissions.ManageMailingListSettings))
        {
            return null;
        }

        var model = new MailingListConsentSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (Enum.IsDefined(model.RemoteAddressMode) && model.RemoteAddressMode != settings.RemoteAddressMode)
        {
            settings.RemoteAddressMode = model.RemoteAddressMode;

            // The addresses members already have are kept the new way, as far as a hash allows.
            await _steps.RequestAsync(MailingListConsentAddressesStep.StepName);
        }

        return Edit(site, settings, context);
    }
}
