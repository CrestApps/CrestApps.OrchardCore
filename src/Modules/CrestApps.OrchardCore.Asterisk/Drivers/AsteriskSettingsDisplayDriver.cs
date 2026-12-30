using CrestApps.OrchardCore.Asterisk.Models;
using CrestApps.OrchardCore.Asterisk.Services;
using CrestApps.OrchardCore.Asterisk.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Telephony;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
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

namespace CrestApps.OrchardCore.Asterisk.Drivers;

/// <summary>
/// Display driver that renders the tenant-configured Asterisk provider settings tab on the telephony settings screen.
/// </summary>
internal sealed class AsteriskSettingsDisplayDriver : SiteDisplayDriver<AsteriskSettings>
{
    private static readonly LocalizationSource _asteriskSource = LocalizationSource.Create<AsteriskSettingsDisplayDriver>("Asterisk");

    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly INotifier _notifier;
    private readonly IAsteriskChannelTenantBindingStore _channelTenantBindingStore;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    protected override string SettingsGroupId
        => TelephonyConstants.SettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="AsteriskSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="optionsUpdateNotifier">The options update notifier.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="channelTenantBindingStores">The optional channel tenant binding stores used to detect live Contact Center calls before an ARI identity change.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AsteriskSettingsDisplayDriver(
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        INotifier notifier,
        IEnumerable<IAsteriskChannelTenantBindingStore> channelTenantBindingStores,
        IHtmlLocalizer<AsteriskSettingsDisplayDriver> htmlLocalizer,
        IStringLocalizer<AsteriskSettingsDisplayDriver> stringLocalizer)
    {
        _optionsUpdateNotifier = optionsUpdateNotifier;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _notifier = notifier;
        _channelTenantBindingStore = channelTenantBindingStores.FirstOrDefault();
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ISite site, AsteriskSettings settings, BuildEditorContext context)
    {
        return Combine(
            BuildCard("AsteriskSettingsProvider_Edit", settings, S["Provider"], "10"),
            BuildCard("AsteriskSettingsVoicemail_Edit", settings, S["Voicemail"], "20"),
            BuildCard("AsteriskSettingsBrowserAudio_Edit", settings, S["Browser audio"], "30"),
            BuildCard("AsteriskSettingsPjsipRealtime_Edit", settings, S["PJSIP realtime"], "40"));
    }

    private ShapeResult BuildCard(string shapeType, AsteriskSettings settings, string cardName, string cardPosition)
    {
        return Initialize<AsteriskSettingsViewModel>(shapeType, model => Populate(settings, model))
            .Location(l => l.Zone("Content", "10").Tab(_asteriskSource).Card(cardName, cardPosition))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TelephonyPermissions.ManageTelephonySettings))
            .OnGroup(SettingsGroupId);
    }

    private static void Populate(AsteriskSettings settings, AsteriskSettingsViewModel model)
    {
        model.IsEnabled = settings.IsEnabled;
        model.BaseUrl = settings.BaseUrl;
        model.UserName = settings.UserName;
        model.ApplicationName = settings.ApplicationName;
        model.EndpointTemplate = settings.EndpointTemplate;
        model.OutboundCallerId = settings.OutboundCallerId;
        model.TimeoutSeconds = settings.TimeoutSeconds > 0
            ? settings.TimeoutSeconds
            : AsteriskConstants.DefaultTimeoutSeconds;
        model.VoicemailContext = settings.VoicemailContext;
        model.VoicemailExtensionTemplate = settings.VoicemailExtensionTemplate;
        model.VoicemailPriority = settings.VoicemailPriority > 0
            ? settings.VoicemailPriority
            : 1;
        model.WebSocketUrl = settings.WebSocketUrl;
        model.SipDomain = settings.SipDomain;
        model.TurnUrls = settings.TurnUrls;
        model.IceTransportPolicy = string.IsNullOrWhiteSpace(settings.IceTransportPolicy)
            ? AsteriskConstants.DefaultIceTransportPolicy
            : settings.IceTransportPolicy;
        model.WebRtcCodecs = string.IsNullOrWhiteSpace(settings.WebRtcCodecs)
            ? AsteriskConstants.DefaultWebRtcCodecs
            : settings.WebRtcCodecs;
        model.PjsipCredentialLifetimeMinutes = settings.PjsipCredentialLifetimeMinutes > 0
            ? settings.PjsipCredentialLifetimeMinutes
            : AsteriskConstants.DefaultPjsipCredentialLifetimeMinutes;
        model.PjsipContactExpirationSeconds = settings.PjsipContactExpirationSeconds > 0
            ? settings.PjsipContactExpirationSeconds
            : AsteriskConstants.DefaultPjsipContactExpirationSeconds;
        model.PjsipRealtimeProviderInvariantName = settings.PjsipRealtimeProviderInvariantName;
        model.PjsipRealtimeTablePrefix = settings.PjsipRealtimeTablePrefix;
        model.Password = settings.StoredPassword.ToInput();
        model.HasPassword = settings.StoredPassword.IsSet;
        model.TurnSharedSecret = settings.StoredTurnSharedSecret.ToInput();
        model.HasTurnSharedSecret = settings.StoredTurnSharedSecret.IsSet;
        model.PjsipRealtimeConnectionString = settings.StoredPjsipRealtimeConnectionString.ToInput();
        model.HasPjsipRealtimeConnectionString = settings.StoredPjsipRealtimeConnectionString.IsSet;
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, AsteriskSettings settings, UpdateEditorContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (!await _authorizationService.AuthorizeAsync(user, TelephonyPermissions.ManageTelephonySettings))
        {
            return null;
        }

        var model = new AsteriskSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var hasChanges = settings.IsEnabled != model.IsEnabled;
        var telephonySettings = site.GetOrCreate<TelephonySettings>();

        // Capture the tenant's current ARI identity BEFORE it is mutated in place below. Abandoning that identity —
        // disabling the provider, or repointing it at a different ARI base URL or Stasis application — releases the
        // ownership of the old (base URL, application) pair, after which a different tenant could claim it. If live
        // channels are still bound to the old identity that would let another tenant subscribe to this tenant's
        // in-flight calls, so the abandonment is rejected while any binding still exists.
        var previousBaseUrl = settings.BaseUrl;
        var previousApplicationName = settings.ApplicationName;
        var previousIsEnabled = settings.IsEnabled;

        if (!model.IsEnabled)
        {
            if (hasChanges && telephonySettings.DefaultProviderName == AsteriskConstants.ProviderTechnicalName)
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

            var normalizedBaseUrl = AsteriskSettingsUtilities.NormalizeBaseUrl(model.BaseUrl);
            var applicationName = model.ApplicationName?.Trim();
            var timeoutSeconds = model.TimeoutSeconds > 0
                ? model.TimeoutSeconds
                : AsteriskConstants.DefaultTimeoutSeconds;
            var voicemailPriority = model.VoicemailPriority > 0
                ? model.VoicemailPriority
                : 1;
            var iceTransportPolicy = string.IsNullOrWhiteSpace(model.IceTransportPolicy)
                ? AsteriskConstants.DefaultIceTransportPolicy
                : model.IceTransportPolicy.Trim();
            var webRtcCodecs = string.IsNullOrWhiteSpace(model.WebRtcCodecs)
                ? AsteriskConstants.DefaultWebRtcCodecs
                : model.WebRtcCodecs.Trim();
            var pjsipCredentialLifetimeMinutes = model.PjsipCredentialLifetimeMinutes > 0
                ? model.PjsipCredentialLifetimeMinutes
                : AsteriskConstants.DefaultPjsipCredentialLifetimeMinutes;
            var pjsipContactExpirationSeconds = model.PjsipContactExpirationSeconds > 0
                ? model.PjsipContactExpirationSeconds
                : AsteriskConstants.DefaultPjsipContactExpirationSeconds;

            hasChanges |= settings.BaseUrl != normalizedBaseUrl;
            hasChanges |= settings.UserName != model.UserName?.Trim();
            hasChanges |= settings.ApplicationName != applicationName;
            hasChanges |= settings.EndpointTemplate != model.EndpointTemplate?.Trim();
            hasChanges |= settings.OutboundCallerId != model.OutboundCallerId?.Trim();
            hasChanges |= settings.TimeoutSeconds != timeoutSeconds;
            hasChanges |= settings.VoicemailContext != model.VoicemailContext?.Trim();
            hasChanges |= settings.VoicemailExtensionTemplate != model.VoicemailExtensionTemplate?.Trim();
            hasChanges |= settings.VoicemailPriority != voicemailPriority;
            hasChanges |= settings.WebSocketUrl != model.WebSocketUrl?.Trim();
            hasChanges |= settings.SipDomain != model.SipDomain?.Trim();
            hasChanges |= settings.TurnUrls != model.TurnUrls?.Trim();
            hasChanges |= settings.IceTransportPolicy != iceTransportPolicy;
            hasChanges |= settings.WebRtcCodecs != webRtcCodecs;
            hasChanges |= settings.PjsipCredentialLifetimeMinutes != pjsipCredentialLifetimeMinutes;
            hasChanges |= settings.PjsipContactExpirationSeconds != pjsipContactExpirationSeconds;
            hasChanges |= settings.PjsipRealtimeProviderInvariantName != model.PjsipRealtimeProviderInvariantName?.Trim();
            hasChanges |= settings.PjsipRealtimeTablePrefix != model.PjsipRealtimeTablePrefix?.Trim();

            settings.BaseUrl = normalizedBaseUrl;
            settings.UserName = model.UserName?.Trim();
            settings.ApplicationName = applicationName;
            settings.EndpointTemplate = model.EndpointTemplate?.Trim();
            settings.OutboundCallerId = model.OutboundCallerId?.Trim();
            settings.TimeoutSeconds = timeoutSeconds;
            settings.VoicemailContext = model.VoicemailContext?.Trim();
            settings.VoicemailExtensionTemplate = model.VoicemailExtensionTemplate?.Trim();
            settings.VoicemailPriority = voicemailPriority;
            settings.WebSocketUrl = model.WebSocketUrl?.Trim();
            settings.SipDomain = model.SipDomain?.Trim();
            settings.TurnUrls = model.TurnUrls?.Trim();
            settings.IceTransportPolicy = iceTransportPolicy;
            settings.WebRtcCodecs = webRtcCodecs;
            settings.PjsipCredentialLifetimeMinutes = pjsipCredentialLifetimeMinutes;
            settings.PjsipContactExpirationSeconds = pjsipContactExpirationSeconds;
            settings.PjsipRealtimeProviderInvariantName = model.PjsipRealtimeProviderInvariantName?.Trim();
            settings.PjsipRealtimeTablePrefix = model.PjsipRealtimeTablePrefix?.Trim();

            if (string.IsNullOrWhiteSpace(settings.BaseUrl) || !Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out _))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["Enter a valid absolute Asterisk ARI URL."]);
            }

            if (string.IsNullOrWhiteSpace(settings.UserName))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.UserName), S["Enter the Asterisk ARI user name."]);
            }

            if (string.IsNullOrWhiteSpace(settings.ApplicationName))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApplicationName), S["Enter the Asterisk Stasis application name."]);
            }

            if (settings.TimeoutSeconds <= 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.TimeoutSeconds), S["Enter a timeout greater than zero."]);
            }

            if (!string.IsNullOrWhiteSpace(settings.WebSocketUrl) &&
                (!Uri.TryCreate(settings.WebSocketUrl, UriKind.Absolute, out var webSocketUri) ||
                !string.Equals(webSocketUri.Scheme, "wss", StringComparison.OrdinalIgnoreCase)))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.WebSocketUrl), S["Enter a valid secure WebSocket URL that starts with wss://."]);
            }

            if (!string.IsNullOrWhiteSpace(settings.WebSocketUrl) && string.IsNullOrWhiteSpace(settings.SipDomain))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.SipDomain), S["Enter the SIP domain for browser registrations."]);
            }

            if (AsteriskSettingsUtilities.ParseDelimitedValues(settings.WebRtcCodecs).Count == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.WebRtcCodecs), S["Enter at least one browser audio codec."]);
            }

            if (settings.PjsipCredentialLifetimeMinutes <= 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PjsipCredentialLifetimeMinutes), S["Enter a credential lifetime greater than zero."]);
            }

            if (settings.PjsipContactExpirationSeconds <= 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PjsipContactExpirationSeconds), S["Enter a contact expiration greater than zero."]);
            }

            // The stored password was given for the ARI address; another scheme, host or port drops it, so it is entered again.
            var storedPassword = CredentialDestination.IsAnotherServer(previousBaseUrl, settings.BaseUrl) ? default : settings.StoredPassword;
            var password = await _serviceProvider.ApplySecretAsync(AsteriskConstants.ProtectorName, storedPassword, model.Password, context.Updater.ModelState, $"{Prefix}.{nameof(model.Password)}");
            var turnSharedSecret = await _serviceProvider.ApplySecretAsync(AsteriskConstants.ProtectorName, settings.StoredTurnSharedSecret, model.TurnSharedSecret, context.Updater.ModelState, $"{Prefix}.{nameof(model.TurnSharedSecret)}", model.RemoveTurnSharedSecret);
            var connectionString = await _serviceProvider.ApplySecretAsync(AsteriskConstants.ProtectorName, settings.StoredPjsipRealtimeConnectionString, model.PjsipRealtimeConnectionString, context.Updater.ModelState, $"{Prefix}.{nameof(model.PjsipRealtimeConnectionString)}", model.RemovePjsipRealtimeConnectionString);

            hasChanges |= settings.StoredPassword != password;
            hasChanges |= settings.StoredTurnSharedSecret != turnSharedSecret;
            hasChanges |= settings.StoredPjsipRealtimeConnectionString != connectionString;

            (settings.Password, settings.PasswordSecretName) = password;
            (settings.TurnSharedSecret, settings.TurnSharedSecretSecretName) = turnSharedSecret;
            (settings.PjsipRealtimeConnectionString, settings.PjsipRealtimeConnectionStringSecretName) = connectionString;

            if (!string.IsNullOrWhiteSpace(settings.WebSocketUrl) && string.IsNullOrWhiteSpace(settings.PjsipRealtimeProviderInvariantName))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PjsipRealtimeProviderInvariantName), S["Enter the PJSIP Realtime ADO.NET provider invariant name."]);
            }

            if (!string.IsNullOrWhiteSpace(settings.WebSocketUrl) &&
                !settings.StoredPjsipRealtimeConnectionString.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PjsipRealtimeConnectionString), S["Enter the PJSIP Realtime connection string."]);
            }

            if (!string.IsNullOrWhiteSpace(settings.PjsipRealtimeTablePrefix) &&
                !AsteriskPjsipRealtimeTablePrefixValidator.IsValid(settings.PjsipRealtimeTablePrefix))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PjsipRealtimeTablePrefix), S["Enter a valid PJSIP Realtime table prefix using only letters, digits, or underscores, optionally qualified with a single schema name."]);
            }

            if (string.IsNullOrWhiteSpace(settings.VoicemailContext) != string.IsNullOrWhiteSpace(settings.VoicemailExtensionTemplate))
            {
                context.Updater.ModelState.AddModelError(
                    Prefix,
                    nameof(model.VoicemailExtensionTemplate),
                    S["Enter both the voicemail context and voicemail extension template, or leave both empty to disable soft-phone voicemail routing."]);
            }

            if (settings.VoicemailPriority <= 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.VoicemailPriority), S["Enter a voicemail priority greater than zero."]);
            }

            if (!settings.StoredPassword.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), S["Enter the Asterisk ARI password."]);
            }
        }

        // Reject abandoning the tenant's live ARI identity while calls are still bound to it. This runs after the
        // in-place mutation so it compares the freshly-applied identity against the captured prior identity using the
        // same normalization the ownership registry applies. Disabling the provider, repointing its base URL, or
        // renaming its Stasis application all abandon the old identity; while any binding still exists the change is
        // refused so another tenant cannot claim the old identity and observe this tenant's in-flight channels.
        if (previousIsEnabled &&
            IsAriIdentityAbandoned(previousBaseUrl, previousApplicationName, settings) &&
            _channelTenantBindingStore is not null &&
            await _channelTenantBindingStore.HasAnyAsync())
        {
            context.Updater.ModelState.AddModelError(
                Prefix,
                S["This Asterisk endpoint still owns one or more live call channels. End or reconcile those calls before you disable the provider or change its ARI URL or Stasis application name."]);
        }

        if (context.Updater.ModelState.IsValid && settings.IsEnabled && string.IsNullOrEmpty(telephonySettings.DefaultProviderName))
        {
            telephonySettings.DefaultProviderName = AsteriskConstants.ProviderTechnicalName;

            site.Put(telephonySettings);

            hasChanges = true;
        }

        if (hasChanges)
        {
            // Every Asterisk service reads AsteriskSettings live through ISiteService, so the only
            // cached projection to refresh is the shared telephony provider map (the Asterisk
            // provider's enabled state), which AsteriskProviderOptionsConfigurations recomputes.
            _optionsUpdateNotifier.RequestUpdate<TelephonyProviderOptions>();
        }

        return Edit(site, settings, context);
    }

    private static bool IsAriIdentityAbandoned(string previousBaseUrl, string previousApplicationName, AsteriskSettings settings)
    {
        if (!settings.IsEnabled)
        {
            return true;
        }

        var previousNormalizedBaseUrl = AsteriskSettingsUtilities.NormalizeBaseUrl(previousBaseUrl);
        var currentNormalizedBaseUrl = AsteriskSettingsUtilities.NormalizeBaseUrl(settings.BaseUrl);

        if (!string.Equals(previousNormalizedBaseUrl, currentNormalizedBaseUrl, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.Equals(previousApplicationName?.Trim(), settings.ApplicationName?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
