using CrestApps.Core;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Marks an AI profile made from an earlier version of another, to run that version beside the current one.
/// </summary>
public sealed class AIProfileVersionCopy
{
    /// <summary>
    /// Gets or sets the profile the version belongs to.
    /// </summary>
    public string SourceProfileId { get; set; }

    /// <summary>
    /// Gets or sets the version the copy runs.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Gets whether a profile is a copy of an earlier version of another. A copy runs only where it is chosen by its ID,
    /// for a test case or a workflow task: it is never offered or exposed as an agent, and it has no permission of its own.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>Whether it is a copy.</returns>
    public static bool IsCopy(AIProfile profile)
        => profile?.Has<AIProfileVersionCopy>() == true;
}
