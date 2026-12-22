using CrestApps.Core.AI.Copilot.Models;
using CrestApps.OrchardCore.AI.Chat.Copilot.Settings;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Copilot;

/// <summary>
/// Configures <see cref="CopilotOptions"/> from shell configuration (appsettings / env vars)
/// first, then overlays values from OrchardCore site settings where present,
/// unprotecting encrypted secrets so the framework layer receives plain values.
/// </summary>
internal sealed class CopilotOptionsConfiguration : IConfigureOptions<CopilotOptions>
{
    private const string SettingsProtectorPurpose = "CrestApps.OrchardCore.AI.Chat.Copilot.Settings";

    private readonly IShellConfiguration _shellConfiguration;
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CopilotOptionsConfiguration"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public CopilotOptionsConfiguration(
        IShellConfiguration shellConfiguration,
        ISiteService siteService,
        IServiceProvider serviceProvider,
        ILogger<CopilotOptionsConfiguration> logger)
    {
        _shellConfiguration = shellConfiguration;
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Configures the <see cref="CopilotOptions"/>.
    /// </summary>
    /// <param name="options">The options.</param>
    public void Configure(CopilotOptions options)
    {
        // 1. Bind from new shell configuration (appsettings.json / environment variables).
        _shellConfiguration.GetSection("CrestApps:AI:Copilot").Bind(options);

        // 2. Overlay with OrchardCore site settings (DB-stored values take precedence).
        // ISiteService.GetSettingsAsync is async but IConfigureOptions.Configure is sync.
        var settings = _siteService.GetSettings<CopilotSettings>();
        var secretSettings = _siteService.GetSettings<CopilotSecretSettings>();

        if (settings.AuthenticationType != default || settings.HasStoredConfiguration(secretSettings))
        {
            options.AuthenticationType = settings.AuthenticationType;
        }

        if (!string.IsNullOrWhiteSpace(settings.ClientId))
        {
            options.ClientId = settings.ClientId;
        }

        if (settings.Scopes is { Length: > 0 })
        {
            options.Scopes = settings.Scopes;
        }

        if (!string.IsNullOrWhiteSpace(settings.ProviderType))
        {
            options.ProviderType = settings.ProviderType;
        }

        if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            options.BaseUrl = settings.BaseUrl;
        }

        if (!string.IsNullOrWhiteSpace(settings.WireApi))
        {
            options.WireApi = settings.WireApi;
        }

        if (!string.IsNullOrWhiteSpace(settings.DefaultModel))
        {
            options.DefaultModel = settings.DefaultModel;
        }

        if (!string.IsNullOrWhiteSpace(settings.AzureApiVersion))
        {
            options.AzureApiVersion = settings.AzureApiVersion;
        }

        // The credentials come from the secrets the site settings name, or from the protected values they hold when they name none.
        var clientSecret = _serviceProvider.ReadOptionsSecret<CopilotOptions>(SettingsProtectorPurpose, new StoredSecret(settings.ProtectedClientSecret, secretSettings.ClientSecretSecretName), _logger);

        if (!string.IsNullOrEmpty(clientSecret))
        {
            options.ClientSecret = clientSecret;
        }

        var apiKey = _serviceProvider.ReadOptionsSecret<CopilotOptions>(SettingsProtectorPurpose, new StoredSecret(settings.ProtectedApiKey, secretSettings.ApiKeySecretName), _logger);

        if (!string.IsNullOrEmpty(apiKey))
        {
            options.ApiKey = apiKey;
        }
    }
}
