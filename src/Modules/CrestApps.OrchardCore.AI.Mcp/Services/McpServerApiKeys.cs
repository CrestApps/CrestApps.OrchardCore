using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Keeps the MCP server's API key only as its SHA-256 hash. A key given in plain text, by a recipe or by an older version
/// that stored the key as given, is replaced with its hash.
/// </summary>
internal static class McpServerApiKeys
{
    /// <summary>
    /// The fewest characters an entered key may have, so that its hash, which leaves the site in a settings export, can't
    /// be guessed back.
    /// </summary>
    public const int MinimumLength = AIApiKeys.MinimumHostKeyLength;

    /// <summary>
    /// Whether a key given in plain text is shorter than <see cref="MinimumLength"/>. The editor refuses such a key; a key
    /// from a recipe or the shell configuration is still used, and the site logs a warning.
    /// </summary>
    /// <param name="apiKey">The key in plain text.</param>
    /// <returns><see langword="true"/> when a key is given and it is too short.</returns>
    public static bool IsTooShort(string apiKey)
        => AIApiKeys.IsHostKeyTooShort(apiKey);

    /// <summary>
    /// Gets the hash of the stored key, also when the key is still in plain text.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <returns>The hash, or <see langword="null"/> when no key is set.</returns>
    public static string GetHash(McpServerSettings settings)
    {
        // A key kept in a secret has no hash here, and the key the secret replaced must not work again.
        if (settings is null || !string.IsNullOrWhiteSpace(settings.ApiKeySecretName))
        {
            return null;
        }

        // The encrypted key an earlier version stored is never the key: others may read it. Protect turns it into its hash.
        if (!string.IsNullOrWhiteSpace(settings.ApiKey) && !ProtectedSettingExtensions.IsProtectedSetting(settings.ApiKey.Trim()))
        {
            return AIApiKeys.Hash(settings.ApiKey.Trim());
        }

        return string.IsNullOrEmpty(settings.ApiKeyHash)
            ? null
            : settings.ApiKeyHash;
    }

    /// <summary>
    /// Gets whether the settings hold a key: its hash, or the name of the secret it is kept in.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns><see langword="true"/> when they do; otherwise <see langword="false"/>.</returns>
    public static bool HasKey(McpServerSettings settings)
        => !string.IsNullOrWhiteSpace(settings?.ApiKeySecretName) || GetHash(settings) is not null;

    /// <summary>
    /// Sets the key: keeps its hash and drops the key itself.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="apiKey">The key in plain text.</param>
    public static void SetKey(McpServerSettings settings, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        settings.ApiKeyHash = AIApiKeys.Hash(apiKey.Trim());
        settings.ApiKey = null;
        settings.ApiKeySecretName = null;
    }

    /// <summary>
    /// Keeps the key in an Orchard Core secret, in place of the key the settings held.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="secretName">The name of the secret.</param>
    public static void SetSecretName(McpServerSettings settings, string secretName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(secretName);

        settings.ApiKeySecretName = secretName.Trim();
        settings.ApiKeyHash = null;
        settings.ApiKey = null;
    }

    /// <summary>
    /// Replaces a key stored in the settings with its hash: one in plain text, or one an earlier version stored encrypted. An
    /// encrypted key this tenant can't read is removed, and so is one the settings no longer use because they name a secret.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <param name="dataProtectionProvider">The provider an earlier version encrypted the key with.</param>
    /// <param name="logger">The logger.</param>
    /// <returns><see langword="true"/> when the settings changed; otherwise <see langword="false"/>.</returns>
    public static bool Protect(McpServerSettings settings, IDataProtectionProvider dataProtectionProvider, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);

        if (string.IsNullOrWhiteSpace(settings?.ApiKey))
        {
            return false;
        }

        var apiKey = settings.ApiKey.Trim();

        settings.ApiKey = null;

        if (!string.IsNullOrWhiteSpace(settings.ApiKeySecretName))
        {
            return true;
        }

        if (ProtectedSettingExtensions.IsProtectedSetting(apiKey))
        {
            apiKey = dataProtectionProvider.UnprotectSettingOrDefault(McpServerSettings.ProtectionPurpose, apiKey, logger, "MCP server API key");
        }

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            SetKey(settings, apiKey);
        }

        return true;
    }

    /// <summary>
    /// Replaces a key stored in the site settings with its hash.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="dataProtectionProvider">The provider an earlier version encrypted the key with.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    public static async Task ProtectStoredKeyAsync(ISiteService siteService, IDataProtectionProvider dataProtectionProvider, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(siteService);

        var site = await siteService.LoadSiteSettingsAsync();
        var renamed = UseSettingsName(site.Properties);
        var changed = false;

        site.Alter<McpServerSettings>(settings => changed = Protect(settings, dataProtectionProvider, logger));

        if (changed || renamed)
        {
            await siteService.UpdateSiteSettingsAsync(site);
        }
    }

    // While a site is set up, its settings aren't stored yet and are found by the exact name only. A recipe may write the name
    // in another letter case, and the settings would then be added a second time.
    private static bool UseSettingsName(JsonObject properties)
    {
        const string name = nameof(McpServerSettings);

        if (properties?.Select(property => property.Key).FirstOrDefault(key => key != name && string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) is not { } written)
        {
            return false;
        }

        var settings = properties[written];
        properties.Remove(written);
        properties[name] = settings;

        return true;
    }
}
