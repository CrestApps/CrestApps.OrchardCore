using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Telnyx.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// Resolves the Telnyx settings and their protected secrets when the tenant options are first loaded.
/// </summary>
internal sealed class TelnyxOptionsConfigurations : IConfigureOptions<TelnyxOptions>
{
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxOptionsConfigurations"/> class.
    /// </summary>
    /// <param name="siteService">The site service used to read Telnyx settings.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public TelnyxOptionsConfigurations(
        ISiteService siteService,
        IServiceProvider serviceProvider,
        ILogger<TelnyxOptionsConfigurations> logger)
    {
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public void Configure(TelnyxOptions options)
    {
        var settings = _siteService.GetSettings<TelnyxSettings>();

        options.IsEnabled = settings.IsEnabled;
        options.ConnectionId = settings.ConnectionId?.Trim();
        options.SipConnectionId = string.IsNullOrWhiteSpace(settings.SipConnectionId)
            ? settings.ConnectionId?.Trim()
            : settings.SipConnectionId.Trim();
        options.OutboundVoiceProfileId = settings.OutboundVoiceProfileId?.Trim();
        options.CredentialLifetimeMinutes = TelnyxCredentialLifetime.Normalize(settings.CredentialLifetimeMinutes);
        options.DefaultOutboundCallerId = settings.DefaultOutboundCallerId?.Trim();
        options.ApiKey = _serviceProvider.ReadOptionsSecret<TelnyxOptions>(TelnyxConstants.ProtectorName, new StoredSecret(settings.ApiKey, settings.ApiKeySecretName), _logger);
        options.TurnCredential = _serviceProvider.ReadOptionsSecret<TelnyxOptions>(TelnyxConstants.ProtectorName, new StoredSecret(settings.TurnCredential, settings.TurnCredentialSecretName), _logger);
        options.TurnUsername = settings.TurnUsername?.Trim();
        options.IceUrls = string.IsNullOrWhiteSpace(settings.IceUrls) ? TelnyxConstants.DefaultStunUrl : settings.IceUrls.Trim();
        options.IceTransportPolicy = string.IsNullOrWhiteSpace(settings.IceTransportPolicy) ? "all" : settings.IceTransportPolicy.Trim();
        options.WebRtcCodecs = settings.WebRtcCodecs?.Trim();
        options.WebRtcRegion = TelnyxSignalingRegions.Normalize(settings.WebRtcRegion);
        options.SipWebSocketUrl = string.IsNullOrWhiteSpace(settings.SipWebSocketUrl)
            ? TelnyxConstants.DefaultSipWebSocketUrl
            : settings.SipWebSocketUrl.Trim();
        options.SipDomain = string.IsNullOrWhiteSpace(settings.SipDomain)
            ? TelnyxConstants.DefaultSipDomain
            : settings.SipDomain.Trim();
        options.EchoTestDestination = settings.EchoTestDestination?.Trim();
        options.OrphanedCallHandling = settings.OrphanedCallHandling;
        options.AnsweringMachineDetection = settings.AnsweringMachineDetection;
        options.NoiseSuppressionEngine = TelnyxNoiseSuppressionService.NormalizeEngine(settings.NoiseSuppressionEngine);
        options.NoiseSuppressionAgentVoice = settings.NoiseSuppressionAgentVoice;
        options.NoiseSuppressionCallerVoice = settings.NoiseSuppressionCallerVoice;
        options.NoiseSuppressionStrength = TelnyxNoiseSuppressionService.NormalizeStrength(settings.NoiseSuppressionStrength);
        options.TtsVoice = string.IsNullOrWhiteSpace(settings.TtsVoice) ? TelnyxConstants.Speech.DefaultVoice : settings.TtsVoice.Trim();
        options.TtsLanguage = string.IsNullOrWhiteSpace(settings.TtsLanguage) ? TelnyxConstants.Speech.DefaultLanguage : settings.TtsLanguage.Trim();

        options.ApiBaseUrl = ResolveApiBaseUrl(settings.ApiBaseUrl);
    }

    private static string ResolveApiBaseUrl(string configuredBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(configuredBaseUrl))
        {
            return TelnyxConstants.DefaultApiBaseUrl;
        }

        var trimmed = configuredBaseUrl.Trim();

        return trimmed.EndsWith('/') ? trimmed : trimmed + '/';
    }
}
