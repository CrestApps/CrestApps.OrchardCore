using CrestApps.Core.AI.Copilot.Models;

namespace CrestApps.OrchardCore.AI.Chat.Copilot.Settings;

/// <summary>
/// The Orchard Core secrets <see cref="CopilotSettings"/> uses. They are a settings object of their own because
/// CrestApps.Core owns <see cref="CopilotSettings"/>, which has no member for the name of a secret.
/// </summary>
public sealed class CopilotSecretSettings
{
    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the GitHub app's client secret. It wins over the
    /// protected client secret in <see cref="CopilotSettings"/>.
    /// </summary>
    public string ClientSecretSecretName { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the provider's API key. It wins over the protected key
    /// in <see cref="CopilotSettings"/>.
    /// </summary>
    public string ApiKeySecretName { get; set; }
}
