using CrestApps.Core.AI.Claude.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Chat.Claude.Settings;

/// <summary>
/// Provides extension methods for claude settings.
/// </summary>
public static class ClaudeSettingsExtensions
{
    /// <summary>
    /// Performs the is configured operation.
    /// </summary>
    /// <param name="settings">The settings.</param>
    public static bool IsConfigured(this ClaudeSettings settings, ClaudeSecretSettings secretSettings = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.AuthenticationType switch
        {
            ClaudeAuthenticationType.ApiKey => new StoredSecret(settings.ProtectedApiKey, secretSettings?.ApiKeySecretName).IsSet,
            _ => false,
        };
    }

    /// <summary>
    /// Performs the is configured operation.
    /// </summary>
    /// <param name="options">The options.</param>
    public static bool IsConfigured(this ClaudeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return !string.IsNullOrWhiteSpace(options.ApiKey);
    }
}
