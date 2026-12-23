using CrestApps.Core.AI.Claude.Models;

namespace CrestApps.OrchardCore.AI.Chat.Claude.Settings;

/// <summary>
/// The Orchard Core secrets <see cref="ClaudeSettings"/> uses. They are a settings object of their own because
/// CrestApps.Core owns <see cref="ClaudeSettings"/>, which has no member for the name of a secret.
/// </summary>
public sealed class ClaudeSecretSettings
{
    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the API key. It wins over the protected key in
    /// <see cref="ClaudeSettings"/>.
    /// </summary>
    public string ApiKeySecretName { get; set; }
}
