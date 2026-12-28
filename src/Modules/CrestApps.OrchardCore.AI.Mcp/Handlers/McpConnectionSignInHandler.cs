using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Keeps the sign-in settings of a remote connection that an update leaves out. CrestApps.Core rebuilds the sign-in from
/// the data of every update. The editor and the AI tools pass none, because they have changed the connection itself, and a
/// recipe may only set the title or rotate the key. Everything but the credentials, such as the user name and the key's
/// header, would be lost. This handler runs before the one of CrestApps.Core and hands it the values the connection has.
/// </summary>
internal sealed class McpConnectionSignInHandler : CatalogEntryHandlerBase<McpConnection>
{
    private static readonly string[] _fields =
    [
        nameof(SseMcpConnectionMetadata.ApiKeyHeaderName),
        nameof(SseMcpConnectionMetadata.ApiKeyPrefix),
        nameof(SseMcpConnectionMetadata.BasicUsername),
        nameof(SseMcpConnectionMetadata.OAuth2TokenEndpoint),
        nameof(SseMcpConnectionMetadata.OAuth2ClientId),
        nameof(SseMcpConnectionMetadata.OAuth2Scopes),
        nameof(SseMcpConnectionMetadata.OAuth2KeyId),
        nameof(SseMcpConnectionMetadata.AdditionalHeaders),
    ];

    /// <summary>
    /// Tells whether an update brings data of its own, as a recipe does, and not only the values this handler hands to the one
    /// of CrestApps.Core.
    /// </summary>
    /// <param name="data">The data of the update.</param>
    /// <returns><see langword="true"/> when it does; otherwise <see langword="false"/>.</returns>
    public static bool BringsData(JsonNode data)
        => data is JsonObject json && json.Any(member => !_fields.Contains(member.Key, StringComparer.Ordinal));

    public override Task UpdatingAsync(UpdatingContext<McpConnection> context, CancellationToken cancellationToken = default)
    {
        // A recipe that sends the endpoint describes the whole connection, and says there what the sign-in is.
        if (context.Data is JsonObject data &&
            !McpConnectionImportHandler.BringsSetting(data, nameof(SseMcpConnectionMetadata.Endpoint)) &&
            context.Model.Source == McpConstants.TransportTypes.Sse &&
            context.Model.TryGet<SseMcpConnectionMetadata>(out var metadata) &&
            JsonSerializer.SerializeToNode(metadata) is JsonObject stored)
        {
            foreach (var field in _fields)
            {
                if (stored[field] is { } value && !McpConnectionImportHandler.BringsSetting(data, field))
                {
                    data[field] = value.DeepClone();
                }
            }
        }

        return Task.CompletedTask;
    }
}
