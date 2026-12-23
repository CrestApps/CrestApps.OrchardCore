using CrestApps.Core.AI.Copilot.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Chat.Copilot.Settings;

/// <summary>
/// Helper methods for validating Copilot site settings.
/// </summary>
public static class CopilotSettingsExtensions
{
    /// <summary>
    /// Determines whether the tenant has stored Copilot settings that should override shell configuration.
    /// </summary>
    /// <param name="settings">The Copilot settings.</param>
    public static bool HasStoredConfiguration(this CopilotSettings settings, CopilotSecretSettings secretSettings = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return !string.IsNullOrWhiteSpace(settings.ClientId) ||
            new StoredSecret(settings.ProtectedClientSecret, secretSettings?.ClientSecretSecretName).IsSet ||
            !string.IsNullOrWhiteSpace(settings.ProviderType) ||
            !string.IsNullOrWhiteSpace(settings.BaseUrl) ||
            new StoredSecret(settings.ProtectedApiKey, secretSettings?.ApiKeySecretName).IsSet ||
            !string.IsNullOrWhiteSpace(settings.DefaultModel) ||
            !string.IsNullOrWhiteSpace(settings.AzureApiVersion);
    }

    /// <summary>
    /// Determines whether the configured Copilot settings are complete enough for runtime use.
    /// </summary>
    /// <param name="settings">The Copilot settings.</param>
    public static bool IsConfigured(this CopilotSettings settings, CopilotSecretSettings secretSettings = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.AuthenticationType switch
        {
            CopilotAuthenticationType.GitHubOAuth =>
            !string.IsNullOrWhiteSpace(settings.ClientId) &&
                new StoredSecret(settings.ProtectedClientSecret, secretSettings?.ClientSecretSecretName).IsSet,
            CopilotAuthenticationType.ApiKey =>
            !string.IsNullOrWhiteSpace(settings.ProviderType) &&
                !string.IsNullOrWhiteSpace(settings.BaseUrl) &&
                    !string.IsNullOrWhiteSpace(settings.DefaultModel) &&
                        (!string.Equals(settings.ProviderType, "azure", StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrWhiteSpace(settings.AzureApiVersion) &&
                                new StoredSecret(settings.ProtectedApiKey, secretSettings?.ApiKeySecretName).IsSet)),
            _ => false,
        };
    }
}
