using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Telnyx.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Telnyx.Drivers;

/// <summary>
/// Renders and persists the UI-driven Telnyx SMS provider settings on the SMS settings group
/// (Configuration → Settings → SMS), alongside OrchardCore's general SMS settings and the Twilio provider.
/// Secrets are stored protected and never re-rendered. Like Orchard Core's own SMS and Twilio settings, the editor is
/// shown and saved only for users who hold <see cref="SmsPermissions.ManageSmsSettings"/>.
/// </summary>
public sealed class TelnyxSmsSettingsDisplayDriver : SiteDisplayDriver<TelnyxSmsSettings>
{
    private static readonly LocalizationSource _telnyxSource = LocalizationSource.Create<TelnyxSmsSettingsDisplayDriver>("Telnyx");

    private readonly IAuthorizationService _authorizationService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public TelnyxSmsSettingsDisplayDriver(
        IAuthorizationService authorizationService,
        IDataProtectionProvider dataProtectionProvider,
        IServiceProvider serviceProvider,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<TelnyxSmsSettingsDisplayDriver> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _dataProtectionProvider = dataProtectionProvider;
        _serviceProvider = serviceProvider;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Orchard Core's SMS settings group, so the Telnyx provider appears under /Admin/Settings/sms.
    /// </remarks>
    protected override string SettingsGroupId => SmsSettings.GroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, TelnyxSmsSettings settings, BuildEditorContext context)
    {
        return Combine(
            BuildCard("TelnyxSmsSettingsProvider_Edit", site, settings, S["Provider"], "10"),
            BuildCard("TelnyxSmsSettingsWebhook_Edit", site, settings, S["Webhook"], "20"),
            BuildCard("TelnyxSmsSettingsAdvanced_Edit", site, settings, S["Advanced"], "30"));
    }

    private ShapeResult BuildCard(string shapeType, ISite site, TelnyxSmsSettings settings, string cardName, string cardPosition)
    {
        return Initialize<TelnyxSmsSettingsViewModel>(shapeType, model =>
            {
                model.IsEnabled = settings.IsEnabled;
                model.ApiKey = new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).ToInput();
                model.HasApiKey = new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).IsSet;
                model.MessagingProfileId = settings.MessagingProfileId;
                model.HasWebhookPublicKey = ProtectedSettingExtensions.HasSecret(settings.WebhookPublicKey);
                model.ApiBaseUrl = settings.ApiBaseUrl;
                model.WebhookUrl = BuildWebhookUrl(site);
            })
            .Location(l => l.Zone("Content", "5").Tab(_telnyxSource, "20").Card(cardName, cardPosition))
            .OnGroup(SettingsGroupId)
            .RenderWhen(() => _authorizationService.AuthorizeAsync(
                _httpContextAccessor.HttpContext?.User,
                SmsPermissions.ManageSmsSettings));
    }

    // Builds the public webhook URL to show the operator. The tenant's canonical site Base URL wins because it is
    // operator-controlled and correct behind any proxy; otherwise the current request is used as a convenience -
    // its host reflects X-Forwarded-* only when OrchardCore's Reverse Proxy feature is enabled to validate the
    // forwarded headers, so an untrusted client cannot inject the address Telnyx is told to call.
    private string BuildWebhookUrl(ISite site)
    {
        var baseUrl = site.BaseUrl?.Trim();

        if (string.IsNullOrEmpty(baseUrl))
        {
            var request = _httpContextAccessor.HttpContext?.Request;

            if (request is not null && request.Host.HasValue)
            {
                baseUrl = $"{request.Scheme}://{request.Host}{request.PathBase}";
            }
        }

        return string.IsNullOrEmpty(baseUrl)
            ? null
            : $"{baseUrl.TrimEnd('/')}/{TelnyxConstants.SmsWebhookPath}";
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, TelnyxSmsSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, SmsPermissions.ManageSmsSettings))
        {
            return null;
        }

        var model = new TelnyxSmsSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.IsEnabled = model.IsEnabled;
        settings.MessagingProfileId = model.MessagingProfileId?.Trim();
        settings.ApiBaseUrl = model.ApiBaseUrl?.Trim();

        // Only overwrite a stored secret when the operator entered a new value. The key is hidden while the provider is off.
        if (settings.IsEnabled)
        {
            (settings.ApiKey, settings.ApiKeySecretName) = await _serviceProvider.ApplySecretAsync(TelnyxConstants.SmsApiKeyProtectorName, new StoredSecret(settings.ApiKey, settings.ApiKeySecretName), model.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(model.ApiKey)}");
        }

        settings.WebhookPublicKey = _dataProtectionProvider.ApplySecret(TelnyxConstants.SmsWebhookProtectorName, settings.WebhookPublicKey, model.WebhookPublicKey);

        // The API key goes to this address as a bearer token, so only an https address on telnyx.com is accepted.
        if (!TelnyxApiAddress.IsAllowed(model.ApiBaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiBaseUrl), S["The API base URL must be an https address on telnyx.com, or empty for the default."]);
        }

        // Validate: an enabled provider needs an API key (stored or newly entered).
        if (settings.IsEnabled && !new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).IsSet)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["An API key is required to enable the Telnyx SMS provider."]);
        }

        if (context.Updater.ModelState.IsValid)
        {
            // The provider options and Orchard Core's provider list are both built from these settings, and both are
            // read through IOptionsMonitor, so signalling them applies the change without restarting the tenant.
            _optionsUpdateNotifier
                .RequestUpdate<TelnyxSmsOptions>()
                .RequestUpdate<SmsProviderOptions>();
        }

        return Edit(site, settings, context);
    }
}
