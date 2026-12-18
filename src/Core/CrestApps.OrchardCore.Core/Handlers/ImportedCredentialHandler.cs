using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.Core.Handlers;

/// <summary>
/// Lets a credential that a recipe or an API call brings replace the secret a record referenced for it, because the
/// secret would win otherwise and the new value would never be used. A reference the same data names is kept.
/// </summary>
/// <typeparam name="T">The record type, which keeps its <see cref="SecretReferences"/> in its properties.</typeparam>
public sealed class ImportedCredentialHandler<T> : CatalogEntryHandlerBase<T>
    where T : ExtensibleEntity
{
    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // An editor passes no data: it has applied the credentials itself.
        if (context.Data is JsonObject data && context.Model.TryGet<SecretReferences>(out var references) && references.Names is not null)
        {
            var properties = Find(data, nameof(ExtensibleEntity.Properties)) as JsonObject;
            var named = Find(Find(properties, nameof(SecretReferences)) as JsonObject, nameof(SecretReferences.Names)) as JsonObject;

            // A credential sits in the metadata object of its provider, or at the top, as the key of an AI deployment does.
            var holders = (properties ?? [])
                .Where(property => !string.Equals(property.Key, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
                .Select(property => property.Value)
                .OfType<JsonObject>()
                .Append(properties)
                .Append(data)
                .ToArray();

            foreach (var credential in references.Names.Keys.ToArray())
            {
                if (!HasText(named, credential) && holders.Any(holder => HasText(holder, credential)))
                {
                    context.Model.SetSecretName(credential, null);
                }
            }
        }

        return Task.CompletedTask;
    }

    private static bool HasText(JsonObject json, string name)
        => Find(json, name) is JsonValue value &&
            value.GetValueKind() == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(value.GetValue<string>());

    private static JsonNode Find(JsonObject json, string name)
        => json?.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
