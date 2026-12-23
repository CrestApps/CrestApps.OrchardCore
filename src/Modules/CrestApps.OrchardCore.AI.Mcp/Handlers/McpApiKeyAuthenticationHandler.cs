using System.Text.Encodings.Web;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Signs an MCP client in with the MCP server's configured API key, through the shared
/// <see cref="ConfiguredApiKeyAuthenticationHandler{TOptions}"/>.
/// </summary>
internal sealed class McpApiKeyAuthenticationHandler : ConfiguredApiKeyAuthenticationHandler<McpApiKeyAuthenticationOptions>
{
    private readonly IOptionsMonitor<McpServerOptions> _mcpServerOptionsMonitor;
    private readonly ISiteService _siteService;
    private readonly McpServerApiKeyCache _apiKeyCache;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpApiKeyAuthenticationHandler"/> class.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="mcpServerOptionsMonitor">The MCP server options monitor.</param>
    /// <param name="siteService">The site service, which holds the name of the secret the key is kept in.</param>
    /// <param name="apiKeyCache">The tenant's cache of the key read from its secret.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="encoder">The encoder.</param>
    public McpApiKeyAuthenticationHandler(
        IOptionsMonitor<McpApiKeyAuthenticationOptions> options,
        IOptionsMonitor<McpServerOptions> mcpServerOptionsMonitor,
        ISiteService siteService,
        McpServerApiKeyCache apiKeyCache,
        ILoggerFactory loggerFactory,
        UrlEncoder encoder)
        : base(options, loggerFactory, encoder)
    {
        _mcpServerOptionsMonitor = mcpServerOptionsMonitor;
        _siteService = siteService;
        _apiKeyCache = apiKeyCache;
    }

    protected override bool IsApiKeyAuthenticationEnabled
        => _mcpServerOptionsMonitor.CurrentValue.AuthenticationType == McpServerAuthenticationType.ApiKey;

    protected override string ConfiguredApiKey => _mcpServerOptionsMonitor.CurrentValue.ApiKey;

    // A key from the application configuration or the settings is in the options. One kept in an Orchard Core secret is read
    // from it again after a few seconds, so the old key stops working soon after the secret is changed or deleted, without
    // saving the settings again.
    protected override async ValueTask<string> ReadConfiguredApiKeyAsync()
    {
        if (!string.IsNullOrEmpty(ConfiguredApiKey))
        {
            return ConfiguredApiKey;
        }

        var settings = await _siteService.GetSettingsAsync<McpServerSettings>();

        if (string.IsNullOrWhiteSpace(settings.ApiKeySecretName))
        {
            return null;
        }

        var services = Context.RequestServices;

        return await _apiKeyCache.GetAsync(
            settings.ApiKeySecretName,
            () => services.ReadSecretAsync(McpServerSettings.ProtectionPurpose, settings.StoredApiKey, Logger));
    }

    protected override string CallerId => "mcp-api-key-user";

    protected override string CallerName => "MCP API Key User";
}

internal sealed class McpApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
}

internal static class McpApiKeyAuthenticationDefaults
{
    /// <summary>
    /// The authentication scheme constant.
    /// </summary>
    public const string AuthenticationScheme = "McpApiKey";
}
