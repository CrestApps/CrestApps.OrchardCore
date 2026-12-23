using System.Text.Json.Nodes;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Resources.Sftp;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Startup(IStringLocalizer<Startup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAISftpMcpResources(entry =>
        {
            entry.DisplayName = S["SFTP"];
            entry.Description = S["Reads content from SFTP servers."];
            entry.SupportedVariables =
            [
                new McpResourceVariable("path") { Description = S["The remote file path on the SFTP server."] },
            ];
        });

        services.Configure<McpResourceSecretOptions>(options
            => options.Add(new McpResourceCredentials(
                SftpResourceConstants.Type,
                typeof(SftpConnectionMetadata),
                nameof(SftpConnectionMetadata.Host),
                SftpResourceConstants.DataProtectionPurpose,
                IsSameServer)));
        services.AddDisplayDriver<McpResource, SftpResourceDisplayDriver>();
        services.AddScoped<IMcpResourceHandler, SftpMcpResourceHandler>();
    }

    private static bool IsSameServer(JsonObject stored, JsonObject incoming, string credential)
    {
        var sameProxy = IsSameProxy(stored, incoming);

        if (string.Equals(credential, nameof(SftpConnectionMetadata.ProxyPassword), StringComparison.OrdinalIgnoreCase))
        {
            return sameProxy;
        }

        // Through another proxy, another server can answer at the same address. The host key would tell them apart, but an
        // earlier import may have changed it.
        return sameProxy &&
            McpResourceCredentials.IsSameAddress(stored, incoming, nameof(SftpConnectionMetadata.Host), nameof(SftpConnectionMetadata.Port), defaultPort: 22);
    }

    private static bool IsSameProxy(JsonObject stored, JsonObject incoming)
    {
        var storedType = GetProxyType(stored);
        var incomingType = GetProxyType(incoming);

        return string.Equals(storedType, incomingType, StringComparison.OrdinalIgnoreCase) &&
            (storedType is null || McpResourceCredentials.IsSameAddress(stored, incoming, nameof(SftpConnectionMetadata.ProxyHost), nameof(SftpConnectionMetadata.ProxyPort), defaultPort: null));
    }

    // No proxy is written as "None" or left out.
    private static string GetProxyType(JsonObject metadata)
        => McpResourceCredentials.GetText(metadata, nameof(SftpConnectionMetadata.ProxyType)) is { } type && !string.Equals(type, "None", StringComparison.OrdinalIgnoreCase)
            ? type
            : null;
}
