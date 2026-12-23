using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Telnyx.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// Resolves <see cref="TelnyxSmsOptions"/> by merging the configuration-driven defaults (the
/// <c>OrchardCore_Sms_Telnyx</c> appsettings section) with the UI-driven site settings, which override when the
/// tenant has enabled the Telnyx SMS provider. Secrets stored in the UI settings are unprotected here so the
/// provider and webhook read plaintext options.
/// </summary>
internal sealed class TelnyxSmsOptionsConfiguration : IConfigureOptions<TelnyxSmsOptions>
{
    private readonly IShellConfiguration _shellConfiguration;
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    public TelnyxSmsOptionsConfiguration(
        IShellConfiguration shellConfiguration,
        ISiteService siteService,
        IServiceProvider serviceProvider,
        ILogger<TelnyxSmsOptionsConfiguration> logger)
    {
        _shellConfiguration = shellConfiguration;
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public void Configure(TelnyxSmsOptions options)
    {
        // 1. Configuration-driven defaults (appsettings). This is the "default" provider: it is enabled purely
        //    from configuration, with no UI, when the section supplies an API key.
        var section = _shellConfiguration.GetSection(TelnyxConstants.SmsConfigurationSection);

        options.ApiKey = section["ApiKey"];
        options.MessagingProfileId = section["MessagingProfileId"];
        options.WebhookPublicKey = section["WebhookPublicKey"];
        options.ApiBaseUrl = ResolveApiBaseUrl(section["ApiBaseUrl"]);
        options.IsEnabled = !string.IsNullOrWhiteSpace(options.ApiKey);

        // 2. UI-driven site settings override the defaults when the tenant enabled the provider.
        var settings = _siteService.GetSettings<TelnyxSmsSettings>();

        if (settings.IsEnabled)
        {
            options.IsEnabled = true;

            options.ApiKey = _serviceProvider.ReadOptionsSecret<TelnyxSmsOptions>(TelnyxConstants.SmsApiKeyProtectorName, new StoredSecret(settings.ApiKey, settings.ApiKeySecretName), _logger) ?? options.ApiKey;

            if (!string.IsNullOrEmpty(settings.MessagingProfileId))
            {
                options.MessagingProfileId = settings.MessagingProfileId.Trim();
            }

            options.WebhookPublicKey = _serviceProvider.ReadSecret(TelnyxConstants.SmsWebhookProtectorName, new StoredSecret(settings.WebhookPublicKey, null), _logger) ?? options.WebhookPublicKey;

            if (!string.IsNullOrWhiteSpace(settings.ApiBaseUrl))
            {
                options.ApiBaseUrl = ResolveApiBaseUrl(settings.ApiBaseUrl);
            }
        }

        // The provider cannot function without an API key, regardless of the enable flag. A key kept in a secret counts also
        // while the secret can't be read: Orchard Core builds its list of SMS providers once from this, so the provider would
        // stay out of it after the secret store answers again. Until then, sending fails as not configured.
        options.IsEnabled = options.IsEnabled &&
            (!string.IsNullOrWhiteSpace(options.ApiKey) || !string.IsNullOrWhiteSpace(settings.ApiKeySecretName));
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
