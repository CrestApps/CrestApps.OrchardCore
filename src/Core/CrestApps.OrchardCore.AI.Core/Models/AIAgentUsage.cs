using CrestApps.Core;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.Models;

/// <summary>
/// The AI agent a request to an AI provider was made for: the AI profile that was running. It is kept in the
/// <see cref="ExtensibleEntity.Properties"/> of the <see cref="AICompletionUsageRecord"/>, whose own
/// <see cref="AICompletionUsageRecord.ProfileId"/> is the profile of the conversation: the profile that called the agent.
/// </summary>
public sealed class AIAgentUsage
{
    /// <summary>
    /// Gets or sets the identifier of the AI profile that was running.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the name the profile had, which still names its usage after the profile is deleted.
    /// </summary>
    public string Name { get; set; }
}
