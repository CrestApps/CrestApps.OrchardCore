using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Keeps the stored API key of a record, such as a provider connection or a deployment, with the server it was entered
/// for when a recipe, or other JSON, updates the record. Other handlers merge the JSON into the record before the handler
/// that owns the key runs, so that handler tells this class what is stored when the record is loaded and asks it for the
/// key to save after the update. Each handler, which lives as long as its scope, has an instance of its own.
/// </summary>
/// <typeparam name="T">The type of the record.</typeparam>
public sealed class StoredApiKeys<T>
    where T : CatalogItem, INameAwareModel
{
    private readonly Dictionary<string, StoredKey> _storedKeys = new(StringComparer.Ordinal);

    /// <summary>
    /// Records the stored address and key of a record that was just loaded.
    /// </summary>
    /// <param name="entry">The loaded record.</param>
    /// <param name="address">The stored address.</param>
    /// <param name="protectedApiKey">The stored, protected key.</param>
    public void Remember(T entry, string address, string protectedApiKey)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.IsNullOrEmpty(entry.ItemId))
        {
            _storedKeys[entry.ItemId] = new StoredKey(address, protectedApiKey);
        }
    }

    /// <summary>
    /// Gets the key to save for an updated record: a key the update gives is used as it is, and a key it leaves out or
    /// blank, as an export does, keeps the stored one, unless the record moved to another server. The stored key is then
    /// removed and a warning is logged.
    /// </summary>
    /// <param name="entry">The updated record.</param>
    /// <param name="address">The address after the update.</param>
    /// <param name="protectedApiKey">The key after the update.</param>
    /// <param name="logger">The logger the warning is written to.</param>
    /// <returns>The protected key to save, or <see langword="null"/> when the record has none.</returns>
    public string GetKeyToSave(T entry, string address, string protectedApiKey, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(logger);

        if (string.IsNullOrEmpty(entry.ItemId) ||
            !_storedKeys.TryGetValue(entry.ItemId, out var stored) ||
            !ProtectedSettingExtensions.HasSecret(stored.ApiKey))
        {
            return protectedApiKey;
        }

        var isBlank = protectedApiKey is not null && string.IsNullOrWhiteSpace(protectedApiKey);

        if (!isBlank && !string.Equals(protectedApiKey, stored.ApiKey, StringComparison.Ordinal))
        {
            return protectedApiKey;
        }

        if (CredentialDestination.IsSameServer(stored.Address, address))
        {
            return stored.ApiKey;
        }

        logger.LogWarning("The {RecordType} '{RecordName}' moved to another server and no API key was given for it. Its stored key was removed, because it is not sent to a new server. Enter the key of the new server.", typeof(T).Name, entry.Name.SanitizeLogValue());

        return null;
    }

    private sealed record StoredKey(string Address, string ApiKey);
}
