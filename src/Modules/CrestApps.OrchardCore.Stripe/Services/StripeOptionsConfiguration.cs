using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Drivers;
using CrestApps.OrchardCore.Stripe.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Builds the runtime <see cref="StripeOptions"/> from the application configuration and the stored site settings.
/// </summary>
/// <remarks>
/// <para>
/// The application configuration (the <c>CrestApps_Stripe</c> section) wins over the settings page, one value at a
/// time: <see cref="StripeConfigurationOptions.IsLive"/> when it is set, and each key of the active mode when it has a
/// value. Every value the configuration leaves out falls back to the stored setting.
/// </para>
/// <para>
/// Configuration wins because it is owned by whoever deploys the tenant. Keys kept in environment variables or a
/// secret store are the ones an operator rotates and audits, so an administrator editing the page must not be able to
/// shadow them silently; the page shows those values as configured from the application settings instead.
/// </para>
/// </remarks>
public sealed class StripeOptionsConfiguration : IConfigureOptions<StripeOptions>
{
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly StripeConfigurationOptions _configurationOptions;
    private readonly ILogger _logger;

    public StripeOptionsConfiguration(
        ISiteService siteService,
        IServiceProvider serviceProvider,
        IOptions<StripeConfigurationOptions> configurationOptions,
        ILogger<StripeOptionsConfiguration> logger)
    {
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _configurationOptions = configurationOptions.Value;
        _logger = logger;
    }

    public void Configure(StripeOptions options)
        => Configure(options, _configurationOptions.IsLive ?? _siteService.GetSettings<StripeSettings>().IsLive);

    /// <summary>
    /// Fills the options with the keys of one mode, whichever mode the site charges in.
    /// </summary>
    /// <param name="options">The options to fill.</param>
    /// <param name="isLive"><see langword="true"/> for the live keys; otherwise the test keys.</param>
    public void Configure(StripeOptions options, bool isLive)
    {
        var settings = _siteService.GetSettings<StripeSettings>();
        var configured = _configurationOptions.GetKeys(isLive);

        var storedPublishableKey = isLive ? settings.LivePublishableKey : settings.TestPublishableKey;

        options.IsLive = isLive;

        options.PublishableKey = configured.HasPublishableKey
            ? configured.PublishableKey.Trim()
            : storedPublishableKey;

        // A stored secret is only unprotected when the configuration does not supply one, so a tenant whose secrets
        // live in configuration never depends on the database holding a readable value.
        options.ApiKey = configured.HasSecretKey
            ? configured.SecretKey.Trim()
            : _serviceProvider.ReadOptionsSecret<StripeOptions>(StripeSettingsDisplayDriver.ProtectionPurpose, settings.GetPrivateSecret(isLive), _logger);

        options.WebhookSecret = configured.HasWebhookSecret
            ? configured.WebhookSecret.Trim()
            : _serviceProvider.ReadOptionsSecret<StripeOptions>(StripeSettingsDisplayDriver.ProtectionPurpose, settings.GetWebhookSecret(isLive), _logger);
    }
}
