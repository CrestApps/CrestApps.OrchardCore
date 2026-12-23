using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

internal sealed class McpConnectionHandler : CatalogEntryAuditHandlerBase<McpConnection>
{
    // CrestApps.Core reads these from the data itself: it protects the credentials, and keeps the stored ones that the
    // data leaves blank. Copying them here again would store what the data holds, in clear text or blank.
    private static readonly HashSet<string> _transportSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(SseMcpConnectionMetadata),
        nameof(StdioMcpConnectionMetadata),
    };

    private readonly Dictionary<string, (ClientAuthenticationType Type, string Endpoint, string TokenEndpoint)> _addresses = new(StringComparer.Ordinal);
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpConnectionHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger, to warn about a secret a recipe leaves behind.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpConnectionHandler(
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        ILogger<McpConnectionHandler> logger,
        IStringLocalizer<McpConnectionHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _logger = logger;
        S = stringLocalizer;
    }

    protected override void SetCreated(McpConnection entry, DateTime createdUtc, string ownerId, string author, bool hasUser)
    {
        entry.CreatedUtc = createdUtc;

        if (hasUser)
        {
            entry.OwnerId = ownerId;
            entry.Author = author;
        }
    }

    public override Task InitializingAsync(InitializingContext<McpConnection> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data, true);

    public override Task LoadedAsync(LoadedContext<McpConnection> context, CancellationToken cancellationToken = default)
    {
        var connection = context.Model;

        if (!string.IsNullOrEmpty(connection?.ItemId))
        {
            var metadata = connection.TryGet<SseMcpConnectionMetadata>(out var stored) ? stored : new SseMcpConnectionMetadata();

            _addresses[connection.ItemId] = (metadata.AuthenticationType, metadata.Endpoint?.ToString(), metadata.OAuth2TokenEndpoint);
        }

        return Task.CompletedTask;
    }

    public override async Task UpdatingAsync(UpdatingContext<McpConnection> context, CancellationToken cancellationToken = default)
    {
        StampModified(context.Model);

        await PopulateAsync(context.Model, context.Data, false);

        KeepSecretsWithTheirServer(context.Model, context.Data);
    }

    // CrestApps.Core, whose handler ran before this one, drops the stored credentials of a connection that a recipe moves to
    // another server, and those of another way to sign in. A secret the connection names is one it doesn't know of. The
    // connection's editor checks its own.
    private void KeepSecretsWithTheirServer(McpConnection connection, JsonNode data)
    {
        if (!McpConnectionSignInHandler.BringsData(data) ||
            string.IsNullOrEmpty(connection.ItemId) ||
            !_addresses.TryGetValue(connection.ItemId, out var stored) ||
            !connection.TryGet<SseMcpConnectionMetadata>(out var metadata))
        {
            return;
        }

        var moved = ConnectionAuthServers.HasMoved(
            stored.Type,
            stored.Endpoint,
            stored.TokenEndpoint,
            metadata.AuthenticationType,
            metadata.Endpoint?.ToString(),
            metadata.OAuth2TokenEndpoint);
        var credentials = ConnectionAuthServers.GetCredentials(metadata.AuthenticationType);
        var removed = connection.RemoveMovedSecretNames(data, credential => moved || !credentials.Contains(credential, StringComparer.OrdinalIgnoreCase));

        if (moved && removed.Count > 0)
        {
            _logger.LogWarning("A recipe moved the MCP connection '{ConnectionName}' to another server without giving its credential again. It no longer uses the secret it named, because a credential is only sent where it was entered for.", connection.DisplayText.SanitizeLogValue());
        }
    }

    public override Task ValidatingAsync(ValidatingContext<McpConnection> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(context.Model.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["DisplayText is required field."], [nameof(McpConnection.DisplayText)]));
        }

        return Task.CompletedTask;
    }

    private Task PopulateAsync(McpConnection connection, JsonNode data, bool isNew)
    {
        if (isNew)
        {
            StampCreated(connection);
        }

        var displayText = data[nameof(McpConnection.DisplayText)]?.ToString();

        if (!string.IsNullOrWhiteSpace(displayText))
        {
            connection.DisplayText = displayText;
        }

        var properties = data[nameof(McpConnection.Properties)]?.AsObject();

        if (properties is not null)
        {
            connection.Properties ??= new Dictionary<string, object>();

            foreach (var (key, value) in properties)
            {
                if (_settingsHandlerProperties.Contains(key))
                {
                    continue;
                }

                // A recipe that names one secret keeps the others, such as the one of a certificate's password.
                if (string.Equals(key, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
                {
                    connection.MergeSecretReferences(value);

                    continue;
                }

                if (!_transportSettings.Contains(key))
                {
                    connection.Properties[key] = value;
                }
            }
        }

        return Task.CompletedTask;
    }
}
