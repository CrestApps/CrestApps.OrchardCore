using CrestApps.Core.AI.Claude.Models;
using CrestApps.OrchardCore.AI.Chat.Claude.Settings;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Claude;

internal sealed class ClaudeOptionsConfiguration : IConfigureOptions<ClaudeOptions>
{
    private const string SettingsProtectorPurpose = "CrestApps.OrchardCore.AI.Chat.Claude.Settings";

    private readonly IShellConfiguration _shellConfiguration;
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClaudeOptionsConfiguration"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public ClaudeOptionsConfiguration(
        IShellConfiguration shellConfiguration,
        ISiteService siteService,
        IServiceProvider serviceProvider,
        ILogger<ClaudeOptionsConfiguration> logger)
    {
        _shellConfiguration = shellConfiguration;
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Configures the <see cref="ClaudeOptions"/>.
    /// </summary>
    /// <param name="options">The options.</param>
    public void Configure(ClaudeOptions options)
    {
        _shellConfiguration.GetSection("CrestApps:AI:Claude").Bind(options);

        var settings = _siteService.GetSettings<ClaudeSettings>();

        if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            options.BaseUrl = settings.BaseUrl;
        }

        if (!string.IsNullOrWhiteSpace(settings.DefaultModel))
        {
            options.DefaultModel = settings.DefaultModel;
        }

        if (settings.AuthenticationType != ClaudeAuthenticationType.ApiKey)
        {
            return;
        }

        var apiKey = _serviceProvider.ReadSecret(
            SettingsProtectorPurpose,
            new StoredSecret(settings.ProtectedApiKey, _siteService.GetSettings<ClaudeSecretSettings>().ApiKeySecretName),
            _logger);

        if (!string.IsNullOrEmpty(apiKey))
        {
            options.ApiKey = apiKey;
        }
    }
}
