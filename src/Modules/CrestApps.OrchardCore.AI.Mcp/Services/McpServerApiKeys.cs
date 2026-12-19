using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Mcp.Models;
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
    public const int MinimumLength = 32;

    /// <summary>
    /// Whether a key given in plain text is shorter than <see cref="MinimumLength"/>. The editor refuses such a key; a key
    /// from a recipe or the shell configuration is still used, and the site logs a warning.
    /// </summary>
    /// <param name="apiKey">The key in plain text.</param>
    /// <returns><see langword="true"/> when a key is given and it is too short.</returns>
    public static bool IsTooShort(string apiKey)
        => !string.IsNullOrWhiteSpace(apiKey) && apiKey.Trim().Length < MinimumLength;

    /// <summary>
    /// Gets the hash of the stored key, also when the key is still in plain text.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <returns>The hash, or <see langword="null"/> when no key is set.</returns>
    public static string GetHash(McpServerSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings?.ApiKey))
        {
            return AIApiKeys.Hash(settings.ApiKey.Trim());
        }

        return string.IsNullOrEmpty(settings?.ApiKeyHash)
            ? null
            : settings.ApiKeyHash;
    }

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
    }

    /// <summary>
    /// Replaces a key stored in plain text with its hash.
    /// </summary>
    /// <param name="settings">The MCP server settings.</param>
    /// <returns><see langword="true"/> when a plain key was replaced; otherwise <see langword="false"/>.</returns>
    public static bool Protect(McpServerSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings?.ApiKey))
        {
            return false;
        }

        SetKey(settings, settings.ApiKey);

        return true;
    }

    /// <summary>
    /// Replaces a key stored in plain text in the site settings with its hash.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <returns>A task that completes when the settings are saved.</returns>
    public static async Task ProtectStoredKeyAsync(ISiteService siteService)
    {
        ArgumentNullException.ThrowIfNull(siteService);

        var site = await siteService.LoadSiteSettingsAsync();
        var changed = false;

        site.Alter<McpServerSettings>(settings => changed = Protect(settings));

        if (changed)
        {
            await siteService.UpdateSiteSettingsAsync(site);
        }
    }
}
