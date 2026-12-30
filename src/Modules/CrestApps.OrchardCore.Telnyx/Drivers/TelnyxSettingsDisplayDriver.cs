using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Telnyx.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Telnyx.Drivers;

/// <summary>
/// Display driver that renders the Telnyx provider settings tab on the telephony settings screen.
/// </summary>
public sealed class TelnyxSettingsDisplayDriver : SiteDisplayDriver<TelnyxSettings>
{
    private static readonly LocalizationSource _telnyxSource = LocalizationSource.Create<TelnyxSettingsDisplayDriver>("Telnyx");

    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly INotifier _notifier;
    private readonly IOmnichannelChannelEndpointManager _addressManager;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    protected override string SettingsGroupId
        => TelephonyConstants.SettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxSettingsDisplayDriver"/> class.
    /// </summary>
    public TelnyxSettingsDisplayDriver(
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IDataProtectionProvider dataProtectionProvider,
        IServiceProvider serviceProvider,
        INotifier notifier,
        IEnumerable<IOmnichannelChannelEndpointManager> addressManagers,
        IHtmlLocalizer<TelnyxSettingsDisplayDriver> htmlLocalizer,
        IStringLocalizer<TelnyxSettingsDisplayDriver> stringLocalizer)
    {
        _optionsUpdateNotifier = optionsUpdateNotifier;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _dataProtectionProvider = dataProtectionProvider;
        _serviceProvider = serviceProvider;
        _notifier = notifier;
        // The address list is a feature of its own; without it the caller ID lists only the stored number.
        _addressManager = addressManagers.FirstOrDefault();
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ISite site, TelnyxSettings settings, BuildEditorContext context)
    {
        var isConnected = !string.IsNullOrWhiteSpace(settings.ConnectionId) && !string.IsNullOrWhiteSpace(settings.SipConnectionId);

        // The connection options appear only once the provider is connected, so their cards do too.
        if (!isConnected)
        {
            return BuildCard("TelnyxSettingsProvider_Edit", settings, S["Provider"], "10");
        }

        return Combine(
            BuildCard("TelnyxSettingsProvider_Edit", settings, S["Provider"], "10"),
            BuildCard("TelnyxSettingsWebhook_Edit", settings, S["Webhook"], "20"),
            BuildCard("TelnyxSettingsCalls_Edit", settings, S["Calls"], "30"),
            BuildCard("TelnyxSettingsNoiseSuppression_Edit", settings, S["Noise suppression"], "40"),
            BuildCard("TelnyxSettingsBrowserWebRtc_Edit", settings, S["Browser WebRTC"], "50"),
            BuildCard("TelnyxSettingsAdvanced_Edit", settings, S["Advanced"], "60"));
    }

    private ShapeResult BuildCard(string shapeType, TelnyxSettings settings, string cardName, string cardPosition)
    {
        return Initialize<TelnyxSettingsViewModel>(shapeType, model => PopulateAsync(settings, model, loadCallerIds: shapeType == "TelnyxSettingsCalls_Edit"))
            .Location(l => l.Zone("Content", "10").Tab(_telnyxSource, "1").Card(cardName, cardPosition))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TelephonyPermissions.ManageTelephonySettings))
            .OnGroup(SettingsGroupId);
    }

    private async ValueTask PopulateAsync(TelnyxSettings settings, TelnyxSettingsViewModel model, bool loadCallerIds)
    {
        model.IsEnabled = settings.IsEnabled;
        model.IsConnected = !string.IsNullOrWhiteSpace(settings.ConnectionId) && !string.IsNullOrWhiteSpace(settings.SipConnectionId);
        model.ConnectionId = settings.ConnectionId;
        model.SipConnectionId = settings.SipConnectionId;
        model.OutboundVoiceProfileId = settings.OutboundVoiceProfileId;
        model.DefaultOutboundCallerId = settings.DefaultOutboundCallerId;
        // Only the shape that shows the caller ID list needs its options.
        if (loadCallerIds)
        {
            model.CallerIdOptions = _addressManager is null
                ? string.IsNullOrWhiteSpace(settings.DefaultOutboundCallerId) ? [] : [new SelectListItem(settings.DefaultOutboundCallerId, settings.DefaultOutboundCallerId, true)]
                : await _addressManager.GetCallerIdOptionsAsync(settings.DefaultOutboundCallerId);
        }

        model.CredentialLifetimeMinutes = TelnyxCredentialLifetime.Normalize(settings.CredentialLifetimeMinutes);
        model.SipWebSocketUrl = settings.SipWebSocketUrl;
        model.SipDomain = settings.SipDomain;
        model.WebRtcCodecs = settings.WebRtcCodecs;
        model.WebRtcRegion = settings.WebRtcRegion;
        model.IceUrls = settings.IceUrls;
        model.TurnUsername = settings.TurnUsername;
        model.IceTransportPolicy = settings.IceTransportPolicy;
        model.EchoTestDestination = settings.EchoTestDestination;
        model.OrphanedCallHandling = settings.OrphanedCallHandling;
        model.AnsweringMachineDetection = settings.AnsweringMachineDetection;
        model.NoiseSuppressionEngine = TelnyxNoiseSuppressionService.NormalizeEngine(settings.NoiseSuppressionEngine).ToString();
        model.NoiseSuppressionAgentVoice = settings.NoiseSuppressionAgentVoice;
        model.NoiseSuppressionCallerVoice = settings.NoiseSuppressionCallerVoice;
        model.NoiseSuppressionStrength = TelnyxNoiseSuppressionService.NormalizeStrength(settings.NoiseSuppressionStrength).ToString();
        model.TtsVoice = settings.TtsVoice;
        model.TtsLanguage = settings.TtsLanguage;
        model.ApiBaseUrl = settings.ApiBaseUrl;
        model.ApiKey = new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).ToInput();
        model.HasApiKey = new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).IsSet;
        model.HasWebhookPublicKey = ProtectedSettingExtensions.HasSecret(settings.WebhookPublicKey);
        model.TurnCredential = new StoredSecret(settings.TurnCredential, settings.TurnCredentialSecretName).ToInput();
        model.HasTurnCredential = new StoredSecret(settings.TurnCredential, settings.TurnCredentialSecretName).IsSet;
        model.WebhookPath = "/" + TelnyxConstants.WebhookPath;
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, TelnyxSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, TelephonyPermissions.ManageTelephonySettings))
        {
            return null;
        }

        var model = new TelnyxSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var hasChanges = settings.IsEnabled != model.IsEnabled;
        var telephonySettings = site.GetOrCreate<TelephonySettings>();

        if (!model.IsEnabled)
        {
            if (hasChanges && telephonySettings.DefaultProviderName == TelnyxConstants.ProviderTechnicalName)
            {
                await _notifier.WarningAsync(H["You have disabled the default telephony provider. The soft phone is now disabled until you designate a new default provider."]);

                telephonySettings.DefaultProviderName = null;

                site.Put(telephonySettings);
            }

            settings.IsEnabled = false;
        }
        else
        {
            settings.IsEnabled = true;

            // An engine this platform does not know is saved as off rather than refused.
            var noiseSuppressionEngine = TelnyxNoiseSuppressionService.NormalizeEngine(model.NoiseSuppressionEngine);
            var noiseSuppressionStrength = TelnyxNoiseSuppressionService.NormalizeStrength(model.NoiseSuppressionStrength);

            // The connection ids (Call Control, SIP, outbound voice profile) are managed by the Connect
            // flow, not this form, so they are never read back from the model here — that keeps a plain Save
            // from wiping the provisioned ids.
            hasChanges |= settings.DefaultOutboundCallerId != Trim(model.DefaultOutboundCallerId);
            hasChanges |= settings.SipWebSocketUrl != Trim(model.SipWebSocketUrl);
            hasChanges |= settings.SipDomain != Trim(model.SipDomain);
            hasChanges |= settings.WebRtcCodecs != Trim(model.WebRtcCodecs);
            hasChanges |= settings.WebRtcRegion != TelnyxSignalingRegions.Normalize(model.WebRtcRegion);
            hasChanges |= settings.IceUrls != Trim(model.IceUrls);
            hasChanges |= settings.TurnUsername != Trim(model.TurnUsername);
            hasChanges |= settings.IceTransportPolicy != Trim(model.IceTransportPolicy);
            hasChanges |= settings.EchoTestDestination != Trim(model.EchoTestDestination);
            hasChanges |= settings.OrphanedCallHandling != model.OrphanedCallHandling;
            hasChanges |= settings.AnsweringMachineDetection != model.AnsweringMachineDetection;
            hasChanges |= settings.NoiseSuppressionEngine != noiseSuppressionEngine;
            hasChanges |= settings.NoiseSuppressionAgentVoice != model.NoiseSuppressionAgentVoice;
            hasChanges |= settings.NoiseSuppressionCallerVoice != model.NoiseSuppressionCallerVoice;
            hasChanges |= settings.NoiseSuppressionStrength != noiseSuppressionStrength;
            hasChanges |= settings.TtsVoice != Trim(model.TtsVoice);
            hasChanges |= settings.TtsLanguage != Trim(model.TtsLanguage);
            hasChanges |= settings.ApiBaseUrl != Trim(model.ApiBaseUrl);
            hasChanges |= settings.CredentialLifetimeMinutes != NormalizeLifetime(model.CredentialLifetimeMinutes);

            settings.DefaultOutboundCallerId = Trim(model.DefaultOutboundCallerId);
            settings.SipWebSocketUrl = Trim(model.SipWebSocketUrl);
            settings.SipDomain = Trim(model.SipDomain);
            settings.WebRtcCodecs = Trim(model.WebRtcCodecs);
            settings.WebRtcRegion = TelnyxSignalingRegions.Normalize(model.WebRtcRegion);
            settings.IceUrls = Trim(model.IceUrls);
            settings.TurnUsername = Trim(model.TurnUsername);
            settings.IceTransportPolicy = Trim(model.IceTransportPolicy);
            settings.EchoTestDestination = Trim(model.EchoTestDestination);
            settings.OrphanedCallHandling = model.OrphanedCallHandling;
            settings.AnsweringMachineDetection = model.AnsweringMachineDetection;
            settings.NoiseSuppressionEngine = noiseSuppressionEngine;
            settings.NoiseSuppressionAgentVoice = model.NoiseSuppressionAgentVoice;
            settings.NoiseSuppressionCallerVoice = model.NoiseSuppressionCallerVoice;
            settings.NoiseSuppressionStrength = noiseSuppressionStrength;
            settings.TtsVoice = Trim(model.TtsVoice);
            settings.TtsLanguage = Trim(model.TtsLanguage);
            settings.ApiBaseUrl = Trim(model.ApiBaseUrl);
            settings.CredentialLifetimeMinutes = NormalizeLifetime(model.CredentialLifetimeMinutes);


            var apiKey = await ApplySecretAsync(context, new StoredSecret(settings.ApiKey, settings.ApiKeySecretName), model.ApiKey, nameof(model.ApiKey));
            var turnCredential = await ApplySecretAsync(context, new StoredSecret(settings.TurnCredential, settings.TurnCredentialSecretName), model.TurnCredential, nameof(model.TurnCredential), model.RemoveTurnCredential);

            hasChanges |= apiKey != new StoredSecret(settings.ApiKey, settings.ApiKeySecretName);
            hasChanges |= turnCredential != new StoredSecret(settings.TurnCredential, settings.TurnCredentialSecretName);

            (settings.ApiKey, settings.ApiKeySecretName) = apiKey;
            (settings.TurnCredential, settings.TurnCredentialSecretName) = turnCredential;

            hasChanges |= ApplySecret(TelnyxConstants.WebhookProtectorName, settings.WebhookPublicKey, model.WebhookPublicKey, value => settings.WebhookPublicKey = value);

            ValidateActiveSettings(settings, model, context);
        }

        if (context.Updater.ModelState.IsValid && settings.IsEnabled && string.IsNullOrEmpty(telephonySettings.DefaultProviderName))
        {
            telephonySettings.DefaultProviderName = TelnyxConstants.ProviderTechnicalName;

            site.Put(telephonySettings);

            hasChanges = true;
        }

        // TelnyxOptions keeps the credentials it was built with, so saving the page is also how a secret that was changed
        // since is picked up.
        if (hasChanges || !string.IsNullOrEmpty(settings.ApiKeySecretName) || !string.IsNullOrEmpty(settings.TurnCredentialSecretName))
        {
            _optionsUpdateNotifier
                .RequestUpdate<TelnyxOptions>()
                .RequestUpdate<TelephonyProviderOptions>();
        }

        return Edit(site, settings, context);
    }

    private void ValidateActiveSettings(TelnyxSettings settings, TelnyxSettingsViewModel model, UpdateEditorContext context)
    {
        // A lifetime inside the soft phone's renewal window renews the credential every few minutes, and a call rung
        // while it is being replaced is refused. An empty value takes the default, as before.
        if (model.CredentialLifetimeMinutes > 0 && model.CredentialLifetimeMinutes < TelnyxCredentialLifetime.MinimumMinutes)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.CredentialLifetimeMinutes),
                S["The credential lifetime must be at least {0} minutes.", TelnyxCredentialLifetime.MinimumMinutes]);
        }

        // The API key goes to this address as a bearer token, so only an https address on telnyx.com is accepted.
        if (!TelnyxApiAddress.IsAllowed(model.ApiBaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiBaseUrl), S["The API base URL must be an https address on telnyx.com, or empty for the default."]);
        }

        // Saving requires only the API key. The connection ids are provisioned by the Connect action, and
        // the webhook public key is pasted after connecting, so neither blocks the initial save.
        if (!new StoredSecret(settings.ApiKey, settings.ApiKeySecretName).IsSet)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["Enter the Telnyx API key, then save and click 'Connect Telnyx'."]);
        }
    }

    private Task<StoredSecret> ApplySecretAsync(UpdateEditorContext context, StoredSecret stored, SecretInputViewModel posted, string fieldName, bool remove = false)
        => _serviceProvider.ApplySecretAsync(TelnyxConstants.ProtectorName, stored, posted, context.Updater.ModelState, $"{Prefix}.{fieldName}", remove);

    private bool ApplySecret(string purpose, string existing, string posted, Action<string> setter)
    {
        var value = _dataProtectionProvider.ApplySecret(purpose, existing, posted);
        setter(value);

        return value != existing;
    }

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int NormalizeLifetime(int minutes)
        => TelnyxCredentialLifetime.Normalize(minutes);
}
