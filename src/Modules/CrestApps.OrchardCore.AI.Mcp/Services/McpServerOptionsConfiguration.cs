using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

internal sealed class McpServerOptionsConfiguration : IConfigureOptions<McpServerOptions>
{
    private readonly ISiteService _siteService;
    private readonly IShellConfiguration _shellConfiguration;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerOptionsConfiguration"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="shellConfiguration">The shell configuration.</param>
    /// <param name="logger">The logger, to warn about a short key in the shell configuration.</param>
    public McpServerOptionsConfiguration(
        ISiteService siteService,
        IShellConfiguration shellConfiguration,
        ILogger<McpServerOptionsConfiguration> logger)
    {
        _siteService = siteService;
        _shellConfiguration = shellConfiguration;
        _logger = logger;
    }

    /// <summary>
    /// Configures the <see cref="McpServerOptions"/> from the stored site settings, then lets the shell
    /// configuration (for example <c>appsettings.json</c>) override the values for deployment scenarios. The site keeps
    /// only the hash of its API key, or the name of the secret that holds it, which <see cref="Handlers.McpApiKeyAuthenticationHandler"/> reads from the settings,
    /// so <see cref="McpServerOptions.ApiKey"/> holds only a key from the shell configuration.
    /// </summary>
    /// <param name="options">The options.</param>
    public void Configure(McpServerOptions options)
    {
        var settings = _siteService.GetSettings<McpServerSettings>();

        options.AuthenticationType = settings.AuthenticationType;
        options.RequireAccessPermission = settings.RequireAccessPermission;
        options.ExposeAllTools = settings.ExposeAllTools;
        options.Tools = settings.Tools is null
            ? []
            : [.. settings.Tools];

        // Prompts and resources are exposed only when picked, like tools.
        options.ExposeAllPrompts = settings.ExposeAllPrompts;
        options.Prompts = settings.Prompts is null ? [] : [.. settings.Prompts];
        options.ExposeAllResources = settings.ExposeAllResources;
        options.Resources = settings.Resources is null ? [] : [.. settings.Resources];
        options.AllowedHosts = settings.AllowedHosts is null ? [] : [.. settings.AllowedHosts];
        options.AllowedOrigins = settings.AllowedOrigins is null ? [] : [.. settings.AllowedOrigins];

        // Preserve backward compatibility by allowing the shell configuration to override the settings.
        var deprecatedSection = _shellConfiguration.GetSection("CrestApps:McpServer");
        var section = _shellConfiguration.GetSection("CrestApps:AI:McpServer");

        deprecatedSection.Bind(options);
        section.Bind(options);

        // The editor refuses a short key; one from the shell configuration is still used, so the site says it is weak.
        if (McpServerApiKeys.IsTooShort(options.ApiKey))
        {
            _logger.LogWarning("The MCP server API key in the shell configuration has fewer than {MinimumLength} characters. Use a longer, random key.", McpServerApiKeys.MinimumLength);
        }
    }
}
