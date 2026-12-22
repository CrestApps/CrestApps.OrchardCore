using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Protects the secrets that a recipe, a deployment import or an API call brings in the metadata of a record, before any
/// other handler copies the data onto the record.
/// </summary>
/// <remarks>
/// It changes the data itself, so it must be registered ahead of every handler that reads it. A secret is a member of a
/// metadata object that <see cref="IngestionSourceSecrets.IsSecret"/> names, and it is protected for the purpose that
/// <see cref="ImportedSecretOptions{T}"/> gives its metadata. A value that data protection already wrote, such as a
/// stored one sent back, is left as it is. A secret of metadata without a purpose, one of nothing but spaces, and a list
/// or an object in the place of one are taken out of the data, so they are never stored in clear text and the record
/// keeps what it has. A handler that throws is only logged and the next one still runs, so every secret is taken out
/// before any is protected.
/// </remarks>
/// <typeparam name="T">The record type.</typeparam>
public sealed class ImportedSecretProtectionHandler<T> : CatalogEntryHandlerBase<T>
    where T : ExtensibleEntity
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ImportedSecretOptions<T> _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportedSecretProtectionHandler{T}"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="options">The purposes the secrets of each metadata object are protected for.</param>
    public ImportedSecretProtectionHandler(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<ImportedSecretOptions<T>> options)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        Protect(context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        Protect(context.Data);

        return Task.CompletedTask;
    }

    private void Protect(JsonNode node)
    {
        // An editor passes no data: it has protected the secrets itself.
        if (node is not JsonObject data)
        {
            return;
        }

        // The handlers that read the data may match its names ignoring case, so every casing is protected.
        var metadataObjects = data
            .Where(member => string.Equals(member.Key, nameof(ExtensibleEntity.Properties), StringComparison.OrdinalIgnoreCase))
            .Select(member => member.Value)
            .OfType<JsonObject>()
            .SelectMany(properties => properties);

        var secrets = new List<(string MetadataName, JsonObject Metadata, string Name, string Value)>();

        foreach (var (metadataName, value) in metadataObjects)
        {
            // Settings are an object. Secrets in a list in their place can't be protected, so they are not stored.
            if (value is JsonArray)
            {
                IngestionSourceSecrets.Remove(value);
            }

            if (value is not JsonObject metadata)
            {
                continue;
            }

            foreach (var (name, member) in metadata.ToArray())
            {
                // A flag such as ValidateAnyCertificate ends like a secret but is a setting, and an empty one says that
                // the data has none.
                if (!IngestionSourceSecrets.IsSecret(name) ||
                    member is null ||
                    member.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
                {
                    continue;
                }

                // A password of digits may be written as a number.
                var text = member.GetValueKind() is JsonValueKind.String or JsonValueKind.Number ? member.ToString() : null;

                if (text is { Length: 0 })
                {
                    continue;
                }

                secrets.Add((metadataName, metadata, name, text));
            }
        }

        // Taken out first, so a failure to protect one leaves none of them in clear text.
        foreach (var secret in secrets)
        {
            secret.Metadata.Remove(secret.Name);
        }

        foreach (var (metadataName, metadata, name, value) in secrets)
        {
            // Without a purpose the feature that reads the secret is off. Spaces are no secret, and stored they would
            // overwrite the one the record has.
            if (string.IsNullOrWhiteSpace(value) || !_options.DataProtectionPurposes.TryGetValue(metadataName, out var purpose))
            {
                continue;
            }

            var protector = _dataProtectionProvider.CreateProtector(purpose);

            // One already protected is stored as it is, even when it can't be read: protected again, it would be sent to
            // the server as the secret.
            metadata[name] = ProtectedSettingExtensions.IsProtectedValue(value) ? value : protector.Protect(value.Trim());
        }
    }
}
