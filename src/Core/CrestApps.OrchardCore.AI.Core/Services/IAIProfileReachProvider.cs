using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Tells the ways callers who are not signed in can reach an AI profile through one feature, such as a chat widget, a
/// browser API key, a phone number or a messaging channel. Every module that puts a profile in front of such callers
/// registers one, so the editors can warn and the AI tools can refuse tools that are not safe for them.
/// </summary>
public interface IAIProfileReachProvider
{
    /// <summary>
    /// Gets the ways callers who are not signed in reach a profile through this feature.
    /// </summary>
    /// <param name="profile">The profile as it is, or as it will be saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A phrase per way in, such as "a browser API key, which is public, may chat with it"; empty when none.</returns>
    Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default);
}
