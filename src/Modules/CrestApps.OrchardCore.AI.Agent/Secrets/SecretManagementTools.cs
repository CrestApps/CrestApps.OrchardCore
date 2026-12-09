using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.Agent.Secrets;

/// <summary>
/// Deletes a secret, as the Delete action of the Secrets admin page does. Features that use it stop authenticating.
/// </summary>
public sealed class DeleteSecretTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteSecret";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The secret's name, from listSecrets." },
        "store": { "type": "string", "description": "The store, when the name is in several stores." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a secret; the features that use it stop authenticating. It cannot be undone.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageSecrets))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("name", out var name);
        arguments.TryGetFirstString("store", out var store);

        var manager = services.GetRequiredService<ISecretManager>();
        var (info, error) = await SecretToolSupport.FindAsync(manager, name, store);

        if (error is not null)
        {
            return $"Nothing was deleted: {error}";
        }

        if (manager.GetStores().FirstOrDefault(candidate => string.Equals(candidate.Name, info.Store, StringComparison.OrdinalIgnoreCase)) is { IsReadOnly: true })
        {
            return $"Nothing was deleted: the store '{info.Store}' is read-only; the secret is removed where that store is kept.";
        }

        await manager.RemoveSecretAsync(info.Name, info.Store);

        return AgentToolResults.Json(new
        {
            deleted = true,
            name = info.Name,
            store = info.Store,
            note = "Features that used this secret stop authenticating until it is replaced.",
        });
    }
}

/// <summary>
/// Moves one or every secret of a writable store to another writable store, as the Secret Stores admin page does,
/// through <see cref="ISecretStoreOperations"/>. No value passes through chat.
/// </summary>
public sealed class MoveSecretsToStoreTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "moveSecretsToStore";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "sourceStore": { "type": "string", "description": "The writable store the secrets are in, from listSecrets." },
        "destinationStore": { "type": "string", "description": "Another writable store to move them to." },
        "name": { "type": "string", "description": "The one secret to move. Leave it out to move every secret of the source store." }
      },
      "required": ["sourceStore", "destinationStore"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Moves one or all secrets from a writable store to another writable store, as the Secret Stores page does. No value passes through chat.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageSecrets))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("sourceStore", out var sourceStore);
        arguments.TryGetFirstString("destinationStore", out var destinationStore);
        arguments.TryGetFirstString("name", out var name);

        var manager = services.GetRequiredService<ISecretManager>();
        var writable = manager.GetStores().Where(store => !store.IsReadOnly).Select(store => store.Name).ToList();
        var source = writable.FirstOrDefault(store => string.Equals(store, sourceStore?.Trim(), StringComparison.OrdinalIgnoreCase));
        var destination = writable.FirstOrDefault(store => string.Equals(store, destinationStore?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (source is null || destination is null || string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            return $"Nothing was moved: give two different writable stores. The writable stores are: {(writable.Count == 0 ? "none" : string.Join(", ", writable))}.";
        }

        var operations = services.GetService<ISecretStoreOperations>();

        if (operations is null)
        {
            return "Nothing was moved: this site can't move secrets between stores.";
        }

        IReadOnlyList<SecretStoreOperationResult> results;

        try
        {
            results = string.IsNullOrWhiteSpace(name)
                ? await operations.MoveAllSecretsAsync(source, destination)
                : [await operations.MoveSecretAsync(name.Trim(), source, destination)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was moved: the store operation could not be completed ({ex.GetType().Name}). Check that both stores are available and that no other move is running.";
        }

        return AgentToolResults.Json(new
        {
            sourceStore = source,
            destinationStore = destination,
            moved = results.Where(result => result.Succeeded).Select(result => result.Name).ToList(),
            failed = results.Where(result => !result.Succeeded).Select(result => new
            {
                name = result.Name,
                reason = result.Failure.ToString(),
                copiedToDestination = result.DestinationSaved,
            }).ToList(),
        });
    }
}

/// <summary>
/// Moves credentials that other features keep in their settings into secrets, as the Migrate Secrets admin page does:
/// it replays that page's editor (one item per credential, from each feature's display driver), ticks the credentials
/// asked for and posts it, so each feature decrypts and moves its own value and its settings then reference the secret.
/// No value passes through chat. Without <c>credentials</c> it lists what can be moved.
/// </summary>
public sealed class MigrateCredentialsToSecretsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "migrateCredentialsToSecrets";

    private const string MigrateField = "Migrate";

    private const string SecretNameField = "SecretName";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "store": { "type": "string", "description": "The writable store that receives the new secrets. Defaults to the first writable store." },
        "credentials": { "type": "array", "items": { "type": "string" }, "description": "The credentials to move, by the key this tool lists them with. Leave it out to list the credentials that can be moved; give [\"all\"] to move every one." },
        "secretNames": { "type": "object", "description": "Optional secret names by credential key, to replace the suggested names." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Moves credentials other features keep in their settings into secrets, as the Migrate Secrets page does. Without credentials it lists what can be moved; no value passes through chat.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageSecrets))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "credentials", out var credentials) ||
            !AgentToolArguments.TryReadJsonObject(arguments, "secretNames", out var secretNames))
        {
            return "Nothing was moved: credentials must be a list and secretNames an object of names by credential key.";
        }

        arguments.TryGetFirstString("store", out var storeName);

        var manager = services.GetRequiredService<ISecretManager>();
        var writable = manager.GetStores().Where(store => !store.IsReadOnly).Select(store => store.Name).ToList();
        var store = string.IsNullOrWhiteSpace(storeName)
            ? writable.FirstOrDefault()
            : writable.FirstOrDefault(candidate => string.Equals(candidate, storeName.Trim(), StringComparison.OrdinalIgnoreCase));

        if (store is null)
        {
            return $"Nothing was moved: give a writable secret store. The writable stores are: {(writable.Count == 0 ? "none" : string.Join(", ", writable))}.";
        }

        var displayManager = services.GetService<IDisplayManager<SecretMigration>>();

        if (displayManager is null)
        {
            return "Nothing was moved: the Secrets feature can't migrate credentials on this site.";
        }

        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var shape = await displayManager.BuildEditorAsync(new SecretMigration { Store = store }, new FormValuesModelUpdater(services, httpContext, null), false, string.Empty, string.Empty);
        var editor = EditorReplay.Capture(services, shape, new EditorModel());
        var items = (editor?.Sections ?? [])
            .Where(section => section.Fields.Any(field => string.Equals(field.Name, MigrateField, StringComparison.Ordinal)))
            .ToList();

        if (items.Count == 0)
        {
            return AgentToolResults.Json(new { store, credentials = Array.Empty<object>(), note = "No feature keeps a credential in its settings that can be moved to a secret." });
        }

        if (credentials is null || credentials.Count == 0)
        {
            return AgentToolResults.Json(new
            {
                store,
                credentials = items.Select(Describe).ToList(),
                note = "Move them with credentials set to their keys, or [\"all\"]. The secret names can be changed with secretNames.",
            });
        }

        var all = credentials.Any(credential => string.Equals(credential, "all", StringComparison.OrdinalIgnoreCase));
        var unknown = credentials.Where(credential => !all && !items.Any(item => string.Equals(item.Name, credential, StringComparison.OrdinalIgnoreCase))).ToList();

        if (unknown.Count > 0)
        {
            return $"Nothing was moved: there is no credential {string.Join(", ", unknown.Select(key => $"'{key}'"))}. The credentials are: {string.Join(", ", items.Select(item => item.Name))}.";
        }

        // Every item is posted as it was built, with Migrate ticked on the chosen ones and the given secret names.
        var changes = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var item in items.Where(item => all || credentials.Contains(item.Name, StringComparer.OrdinalIgnoreCase)))
        {
            var change = new JsonObject { [MigrateField] = true };
            var givenName = secretNames?.FirstOrDefault(entry => string.Equals(entry.Key, item.Name, StringComparison.OrdinalIgnoreCase)).Value;

            if (givenName is JsonValue nameValue && nameValue.TryGetValue<string>(out var newName) && !string.IsNullOrWhiteSpace(newName))
            {
                change[SecretNameField] = newName.Trim();
            }

            changes[item.Name] = change;
        }

        var migration = new SecretMigration { Store = store };
        var updater = new FormValuesModelUpdater(services, httpContext, EditorReplay.BuildFormValues(editor, changes));

        await displayManager.UpdateEditorAsync(migration, updater, false, string.Empty, string.Empty);
        await migration.UpdateSettingsAsync();

        if (migration.Results.Any(result => result.Succeeded))
        {
            // As the page does: the features read their settings again when the tenant reloads.
            services.GetService<IShellReleaseManager>()?.RequestRelease();
        }

        return AgentToolResults.Json(new
        {
            store,
            moved = migration.Results.Where(result => result.Succeeded).Select(result => new { credential = result.DisplayName, secret = result.SecretName }).ToList(),
            failed = migration.Results.Where(result => !result.Succeeded).Select(result => new { credential = result.DisplayName, secret = result.SecretName, reason = result.Error.ToString() }).ToList(),
            note = migration.Results.Any(result => !result.Succeeded)
                ? "The credentials that could not be moved keep their settings unchanged."
                : "The features now read these credentials from their secrets; the site reloads when this request ends.",
        });
    }

    private static object Describe(EditorSection section)
        => new
        {
            key = section.Name,
            group = Read(section, "Group"),
            credential = Read(section, "DisplayName"),
            suggestedSecretName = Read(section, SecretNameField),
        };

    private static string Read(EditorSection section, string field)
        => section.Values[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
