using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.Core.Handlers;

/// <summary>
/// Settles which one a record uses when a recipe or an API call brings a credential or names a secret for it. A credential
/// the data brings replaces the secret the record referenced, because the secret would win otherwise and the new value
/// would never be used. A secret the data names replaces the value the record stored: left in the record, a later update
/// could bring a retired password back.
/// </summary>
/// <typeparam name="T">The record type, which keeps its <see cref="SecretReferences"/> in its properties.</typeparam>
public sealed class ImportedCredentialHandler<T> : CatalogEntryHandlerBase<T>
    where T : ExtensibleEntity
{
    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        Apply(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        Apply(context.Model, context.Data);

        return Task.CompletedTask;
    }

    private static void Apply(T model, JsonNode node)
    {
        // An editor passes no data: it has applied the credentials itself.
        if (node is not JsonObject data)
        {
            return;
        }

        var properties = Find(data, nameof(ExtensibleEntity.Properties)) as JsonObject;
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(properties).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // A credential sits in the metadata object of its provider, or at the top, as the key of an AI deployment does.
        var holders = (properties ?? [])
            .Where(property => !IsReferences(property.Key))
            .Select(property => property.Value)
            .OfType<JsonObject>()
            .Append(properties)
            .Append(data)
            .ToArray();

        foreach (var credential in named)
        {
            RemoveStoredValue(model, credential);

            // Also from the data, for a handler that applies it after this one.
            foreach (var holder in holders)
            {
                RemoveText(holder, credential);
            }
        }

        if (!model.TryGet<SecretReferences>(out var references))
        {
            return;
        }

        foreach (var credential in references.Names.Keys.Where(name => !named.Contains(name)).ToArray())
        {
            if (holders.Any(holder => FindText(holder, credential) is not null))
            {
                model.SetSecretName(credential, null);
            }
        }
    }

    private static void RemoveStoredValue(T model, string credential)
    {
        foreach (var (key, value) in model.Properties?.ToArray() ?? [])
        {
            if (IsReferences(key))
            {
                continue;
            }

            if (string.Equals(key, credential, StringComparison.OrdinalIgnoreCase))
            {
                model.Properties.Remove(key);
            }
            else if (JsonSerializer.SerializeToNode(value, ExtensibleEntityExtensions.JsonSerializerOptions) is JsonObject metadata && RemoveText(metadata, credential))
            {
                model.Properties[key] = metadata;
            }
        }
    }

    private static bool RemoveText(JsonObject json, string name)
        => FindText(json, name) is { } key && json.Remove(key);

    // The name the member has in the JSON, or null when it holds no text. A key of digits may be written as a number.
    private static string FindText(JsonObject json, string name)
        => json?.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase) &&
            property.Value is JsonValue value &&
            value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number &&
            !string.IsNullOrWhiteSpace(value.ToString())).Key;

    private static bool IsReferences(string name)
        => string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase);

    private static JsonNode Find(JsonObject json, string name)
        => json?.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
