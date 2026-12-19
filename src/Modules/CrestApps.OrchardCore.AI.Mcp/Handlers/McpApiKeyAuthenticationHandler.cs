using System.Text.Encodings.Web;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Signs an MCP client in with the MCP server's configured API key, through the shared
/// <see cref="ConfiguredApiKeyAuthenticationHandler{TOptions}"/>. A key in the shell configuration is compared as given;
/// otherwise the key is compared with the hash kept in the MCP server settings. Both compare in constant time.
/// </summary>
internal sealed class McpApiKeyAuthenticationHandler : ConfiguredApiKeyAuthenticationHandler<McpApiKeyAuthenticationOptions>
{
    private readonly IOptionsMonitor<McpServerOptions> _mcpServerOptionsMonitor;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpApiKeyAuthenticationHandler"/> class.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="mcpServerOptionsMonitor">The MCP server options monitor.</param>
    /// <param name="siteService">The site service, for the hash of the key kept in the MCP server settings.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="encoder">The encoder.</param>
    public McpApiKeyAuthenticationHandler(
        IOptionsMonitor<McpApiKeyAuthenticationOptions> options,
        IOptionsMonitor<McpServerOptions> mcpServerOptionsMonitor,
        ISiteService siteService,
        ILoggerFactory loggerFactory,
        UrlEncoder encoder)
        : base(options, loggerFactory, encoder)
    {
        _mcpServerOptionsMonitor = mcpServerOptionsMonitor;
        _siteService = siteService;
    }

    protected override bool IsApiKeyAuthenticationEnabled
        => _mcpServerOptionsMonitor.CurrentValue.AuthenticationType == McpServerAuthenticationType.ApiKey;

    // Only a key from the shell configuration: the site settings keep the hash of their key.
    protected override string ConfiguredApiKey => _mcpServerOptionsMonitor.CurrentValue.ApiKey;

    protected override async ValueTask<bool> HasConfiguredApiKeyAsync()
        => !string.IsNullOrEmpty(ConfiguredApiKey) || await GetStoredHashAsync() is not null;

    protected override async ValueTask<bool> MatchesConfiguredApiKeyAsync(string presented)
    {
        var configured = ConfiguredApiKey;

        if (!string.IsNullOrEmpty(configured))
        {
            return KeysMatch(presented, configured);
        }

        return HashMatches(presented, await GetStoredHashAsync());
    }

    protected override AIServiceIdentityKind ServiceIdentityKind => AIServiceIdentityKind.McpKey;

    // The settings key acts as a visitor unless the settings map it to a role.
    protected override async ValueTask<string> GetKeyRoleNameAsync()
        => (await _siteService.GetSettingsAsync<McpServerSettings>()).KeyRoleName;

    private async Task<string> GetStoredHashAsync()
        => McpServerApiKeys.GetHash(await _siteService.GetSettingsAsync<McpServerSettings>());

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
