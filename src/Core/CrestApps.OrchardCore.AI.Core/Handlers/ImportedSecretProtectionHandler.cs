using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Protects the secrets that a recipe, a deployment import or an API call brings in the metadata of a record, before any
/// other handler copies the data onto the record.
/// </summary>
/// <remarks>
/// It changes the data itself, so it must be registered ahead of every handler that reads it. A secret is a member of a
/// metadata object that <see cref="IngestionSourceSecrets.IsSecret"/> names, and it is protected for the purpose that
/// <see cref="ImportedSecretOptions{T}"/> gives its metadata. The record's own encrypted value sent back is left as it is.
/// Any other encrypted text is taken out: whoever has it, such as from an old export, may not know the secret, and could
/// have it sent to a server of their own. A secret of metadata without a purpose, one of nothing but spaces, and a list or
/// an object in the place of one are taken out too, so they are never stored in clear text and the record keeps what it has. The log names a clear-text secret that was not stored, except one of nothing but spaces. A handler
/// that throws is only logged and the next one still runs, so every secret is taken out before any is protected.
/// </remarks>
/// <typeparam name="T">The record type.</typeparam>
public sealed class ImportedSecretProtectionHandler<T> : CatalogEntryHandlerBase<T>
    where T : ExtensibleEntity
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ImportedSecretOptions<T> _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportedSecretProtectionHandler{T}"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="options">The purposes the secrets of each metadata object are protected for.</param>
    /// <param name="logger">The logger.</param>
    public ImportedSecretProtectionHandler(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<ImportedSecretOptions<T>> options,
        ILogger<ImportedSecretProtectionHandler<T>> logger)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        Protect(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<T> context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        Protect(context.Model, context.Data);

        return Task.CompletedTask;
    }

    private void Protect(T model, JsonNode node)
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
            if (value is null)
            {
                LogNotStored(model, data, metadataName, name, "it is not text");

                continue;
            }

            // Spaces are no secret, and stored they would overwrite the one the record has.
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            // Without a purpose the feature that reads the secret is off.
            if (!_options.DataProtectionPurposes.TryGetValue(metadataName, out var purpose))
            {
                // One already protected is most often the record's own, which a recipe step copies into the data and which stays.
                if (!ProtectedSettingExtensions.IsProtectedSetting(value))
                {
                    LogNotStored(model, data, metadataName, name, "no enabled feature protects it");
                }

                continue;
            }

            if (ProtectedSettingExtensions.IsProtectedSetting(value))
            {
                // The record's own is stored as it is, even when it can't be read: protected again, it would be sent to the
                // server as the secret.
                if (string.Equals(value, GetStoredText(model, metadataName, name), StringComparison.Ordinal))
                {
                    metadata[name] = value;
                }
                else
                {
                    LogNotStored(model, data, metadataName, name, "it is already encrypted");
                }

                continue;
            }

            metadata[name] = _dataProtectionProvider.CreateProtector(purpose).Protect(value.Trim());
        }
    }

    private static string GetStoredText(T model, string metadataName, string name)
    {
        var stored = model?.Properties?.FirstOrDefault(property => string.Equals(property.Key, metadataName, StringComparison.OrdinalIgnoreCase)).Value;

        return JsonSerializer.SerializeToNode(stored, ExtensibleEntityExtensions.JsonSerializerOptions) is JsonObject metadata
            ? metadata.FirstOrDefault(member => string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)).Value?.ToString()
            : null;
    }

    // A new record gets its title and the id of the data later, so the title in the data says which one it is.
    private void LogNotStored(T model, JsonObject data, string metadataName, string credential, string reason)
        => _logger.LogWarning(
            "The credential '{Credential}' in '{Metadata}' of the {RecordType} '{Record}' was not stored, because {Reason}.",
            credential.SanitizeLogValue(),
            metadataName.SanitizeLogValue(),
            typeof(T).Name,
            (data[nameof(IDisplayTextAwareModel.DisplayText)]?.ToString() ?? (model as CatalogItem)?.ItemId).SanitizeLogValue(),
            reason);
}
