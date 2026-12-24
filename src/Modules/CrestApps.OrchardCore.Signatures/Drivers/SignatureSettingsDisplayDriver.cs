using CrestApps.Core.Security;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Signatures.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Signatures.Drivers;

/// <summary>
/// <b>Settings</b> → <b>Signatures</b>: the consent text shown above every signature, and its version, which goes up
/// each time the text changes; how long a signing link works; and how the evidence keeps network addresses.
/// </summary>
internal sealed class SignatureSettingsDisplayDriver : SiteDisplayDriver<SignatureSettings>
{
    private const int MaxConsentTextLength = 4000;

    private static readonly LocalizationSource _consentSource = LocalizationSource.Create<SignatureSettingsDisplayDriver>("Consent to sign electronically");
    private static readonly LocalizationSource _evidenceSource = LocalizationSource.Create<SignatureSettingsDisplayDriver>("Evidence and links");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAssentEvidenceFactory _evidence;

    internal readonly IStringLocalizer S;

    public SignatureSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IAssentEvidenceFactory evidence,
        IStringLocalizer<SignatureSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _evidence = evidence;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => SignaturesConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, SignatureSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<SignatureSettingsViewModel>("SignatureSettingsConsent_Edit", async model =>
            {
                model.ConsentText = settings.ConsentText;
                model.ConsentTextVersion = settings.ConsentTextVersion;
                model.DefaultConsentText = string.IsNullOrWhiteSpace(settings.ConsentText)
                    ? (await _evidence.GetConsentTextAsync()).Text
                    : null;
            })
                .Location(l => l.Zone("Content", "1").Card(_consentSource, "1"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId),
            Initialize<SignatureSettingsViewModel>("SignatureSettingsEvidence_Edit", model =>
            {
                model.RemoteAddressMode = settings.RemoteAddressMode;
                model.LinkLifetimeDays = settings.LinkLifetimeDays;
            })
                .Location(l => l.Zone("Content", "2").Card(_evidenceSource, "2"))
                .RenderWhen(CanManageAsync)
                .OnGroup(SettingsGroupId));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, SignatureSettings settings, UpdateEditorContext context)
    {
        if (!await CanManageAsync())
        {
            return null;
        }

        var model = new SignatureSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var text = string.IsNullOrWhiteSpace(model.ConsentText) ? null : model.ConsentText.Trim();

        if (text?.Length > MaxConsentTextLength)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConsentText), S["The consent text can't be longer than {0} characters.", MaxConsentTextLength]);
        }
        else if (!string.Equals(text, settings.ConsentText, StringComparison.Ordinal))
        {
            // Every signature keeps the text and the version it was shown, so a change is a new version.
            settings.ConsentText = text;
            settings.ConsentTextVersion = Math.Max(settings.ConsentTextVersion, 0) + 1;
        }

        if (model.LinkLifetimeDays is < 1 or > 3650)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.LinkLifetimeDays), S["A link works between 1 and 3650 days."]);
        }
        else
        {
            settings.LinkLifetimeDays = model.LinkLifetimeDays;
        }

        if (Enum.IsDefined(model.RemoteAddressMode))
        {
            settings.RemoteAddressMode = model.RemoteAddressMode;
        }

        return Edit(site, settings, context);
    }

    private Task<bool> CanManageAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, SignaturesPermissions.ManageSignatureRequests);
}
