using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Agent.AIModels;

/// <summary>
/// Creates or changes an AI provider connection by replaying the connection's admin editor (name, endpoint,
/// authentication type...), as the Provider Connections page does. The key is never set from the chat: secret fields
/// are kept as they are, so a new connection that needs a key gets it on the page. A connection defined in configuration,
/// or one the running assistant talks to, is not changed. Without changes it returns the editor's sections and schema.
/// </summary>
public sealed class SaveAIProviderConnectionTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveAIProviderConnection";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "connectionId": { "type": "string", "description": "The connection to change, from listAIProviderConnections. Leave it out to create one." },
        "providerName": { "type": "string", "description": "For a new connection: the provider, such as OpenAI, Azure or Ollama, from listAIProviderConnections." },
        "changes": { "type": "object", "description": "The fields to change, keyed by section and then by field, as this tool returns them without changes. Leave it out to read the editor." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads (no changes) or creates and changes an AI provider connection by replaying its editor: name, endpoint, authentication type. The key is typed on the page, never in chat.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageProviderConnections))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("connectionId", out var connectionId);
        arguments.TryGetFirstString("providerName", out var providerName);

        var manager = services.GetRequiredService<INamedSourceCatalogManager<AIProviderConnection>>();
        var isNew = string.IsNullOrWhiteSpace(connectionId);
        AIProviderConnection connection;

        if (isNew)
        {
            var sources = services.GetRequiredService<IOptions<AIOptions>>().Value.ConnectionSources;

            if (string.IsNullOrWhiteSpace(providerName) || !sources.ContainsKey(providerName.Trim()))
            {
                return $"Nothing was saved: a new connection needs its providerName, one of {string.Join(", ", sources.Keys)}.";
            }

            connection = await manager.NewAsync(providerName.Trim(), cancellationToken: cancellationToken);
        }
        else
        {
            connection = await manager.FindByIdAsync(connectionId.Trim(), cancellationToken);

            if (connection is null)
            {
                return $"Nothing was saved: there is no provider connection with the ID '{connectionId.Trim()}'. Use listAIProviderConnections to find it.";
            }

            if (connection.IsReadOnly)
            {
                return "Nothing was saved: this connection is defined in the site's configuration and can't be changed here.";
            }

            if ((await AIConfigurationGuard.GetProtectedModelsAsync(services, cancellationToken)).IsProtected(connection))
            {
                return AIProfileToolSupport.RunningAssistantRefusal($"the connection '{connection.GetDisplayName()}'", null);
            }
        }

        var editor = await DisplayEditorReplay.BuildAsync(services, connection, isNew);

        if (editor is null || editor.Sections.Count == 0)
        {
            return "Nothing was saved: the connection's editor has no section you can see.";
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "changes", out var changes) || changes is null || changes.Count == 0)
        {
            return AgentToolResults.Json(new
            {
                id = isNew ? null : connection.ItemId,
                provider = connection.Source,
                sections = DisplayEditorReplay.Describe(editor, withSchema: true),
                cannotChange = editor.Unsupported.Count > 0 ? editor.Unsupported : null,
                note = "Send changes keyed by section and then by field. A key or password is typed on the Provider Connections page.",
            });
        }

        var (problems, modelState) = await DisplayEditorReplay.ReplayAsync(services, connection, isNew, editor, changes, TheName);

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        if (!modelState.IsValid)
        {
            return AgentToolResults.Json(new
            {
                saved = false,
                errors = DisplayEditorReplay.DescribeErrors(modelState),
                note = "Nothing was saved. Fix the fields named in the errors and try again.",
            });
        }

        // As the page: the tenant reloads so the clients use the new connection.
        services.GetRequiredService<IShellReleaseManager>().RequestRelease();

        if (isNew)
        {
            await manager.CreateAsync(connection, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(connection, cancellationToken: cancellationToken);
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = isNew,
            id = connection.ItemId,
            name = connection.Name,
            provider = connection.Source,
            note = isNew
                ? "If the provider needs a key, a person types it on the connection's edit page; until then calls through it fail."
                : "The site reloads when this request ends so the new settings apply; the chat may reconnect.",
        });
    }
}

/// <summary>
/// Deletes an AI provider connection that no deployment uses, as the Delete action of the Provider Connections page does.
/// A connection defined in configuration, or one the running assistant talks to, is not deleted.
/// </summary>
public sealed class DeleteAIProviderConnectionTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteAIProviderConnection";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "connectionId": { "type": "string", "description": "The connection, from listAIProviderConnections." }
      },
      "required": ["connectionId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes an AI provider connection that no deployment uses. It cannot be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageProviderConnections))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("connectionId", out var connectionId);

        var manager = services.GetRequiredService<INamedSourceCatalogManager<AIProviderConnection>>();
        var connection = string.IsNullOrWhiteSpace(connectionId) ? null : await manager.FindByIdAsync(connectionId.Trim(), cancellationToken);

        if (connection is null)
        {
            return $"Nothing was deleted: there is no provider connection with the ID '{connectionId}'. Use listAIProviderConnections to find it.";
        }

        if (connection.IsReadOnly)
        {
            return "Nothing was deleted: this connection is defined in the site's configuration.";
        }

        if ((await AIConfigurationGuard.GetProtectedModelsAsync(services, cancellationToken)).IsProtected(connection))
        {
            return AIProfileToolSupport.RunningAssistantRefusal($"the connection '{connection.GetDisplayName()}'", null);
        }

        // A deployment that names the connection would stop working.
        var users = (await services.GetRequiredService<INamedSourceCatalogManager<AIDeployment>>().GetAllAsync(cancellationToken))
            .Where(deployment => AIModelToolSupport.UsesConnection(deployment, connection))
            .Select(deployment => deployment.Name)
            .ToList();

        if (users.Count > 0)
        {
            return $"Nothing was deleted: the deployments {string.Join(", ", users)} use this connection. Move them to another connection, or delete them, first.";
        }

        if (!await manager.DeleteAsync(connection, cancellationToken))
        {
            return "Nothing was deleted: the connection could not be removed. Delete it on the Provider Connections page.";
        }

        services.GetRequiredService<IShellReleaseManager>().RequestRelease();

        return AgentToolResults.Json(new { deleted = true, id = connection.ItemId, name = connection.Name, provider = connection.Source });
    }
}
