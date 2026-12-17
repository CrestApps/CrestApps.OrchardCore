using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

internal sealed class McpServerOptionsConfiguration : IConfigureOptions<McpServerOptions>
{
    private readonly ISiteService _siteService;
    private readonly IShellConfiguration _shellConfiguration;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerOptionsConfiguration"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="shellConfiguration">The shell configuration.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public McpServerOptionsConfiguration(
        ISiteService siteService,
        IShellConfiguration shellConfiguration,
        IServiceProvider serviceProvider,
        ILogger<McpServerOptionsConfiguration> logger)
    {
        _siteService = siteService;
        _shellConfiguration = shellConfiguration;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Configures the <see cref="McpServerOptions"/> from the stored site settings, then lets the shell
    /// configuration (for example <c>appsettings.json</c>) override the values for deployment scenarios.
    /// </summary>
    /// <param name="options">The options.</param>
    public void Configure(McpServerOptions options)
    {
        var settings = _siteService.GetSettings<McpServerSettings>();

        options.AuthenticationType = settings.AuthenticationType;
        options.ApiKey = ReadApiKey(settings);
        options.RequireAccessPermission = settings.RequireAccessPermission;
        options.ExposeAllTools = settings.ExposeAllTools;
        options.Tools = settings.Tools is null
            ? []
            : [.. settings.Tools];

        // Preserve backward compatibility by allowing the shell configuration to override the settings.
        var deprecatedSection = _shellConfiguration.GetSection("CrestApps:McpServer");
        var section = _shellConfiguration.GetSection("CrestApps:AI:McpServer");

        deprecatedSection.Bind(options);
        section.Bind(options);
    }

    private string ReadApiKey(McpServerSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.ApiKeySecretName))
        {
            return _serviceProvider.ReadSecret(McpServerSettings.ProtectionPurpose, settings.StoredApiKey, _logger);
        }

        // A key saved before keys were encrypted, or set by a recipe, is in clear text and is used as it is.
        return DataProtectionHelper.Unprotect(
            _serviceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector(McpServerSettings.ProtectionPurpose),
            settings.ApiKey,
            _logger,
            "The stored MCP server API key is not encrypted with this tenant's data protection keys, so it is used as it is. Enter it again in the AI settings to encrypt it.");
    }
}
