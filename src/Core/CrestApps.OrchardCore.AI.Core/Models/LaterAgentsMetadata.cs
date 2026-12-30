namespace CrestApps.OrchardCore.AI.Core.Models;

/// <summary>
/// The agents a profile gets as soon as the site has them. Its template announced them, and their features were off when
/// the profile was made.
/// </summary>
public sealed class LaterAgentsMetadata
{
    /// <summary>
    /// Gets or sets the names of the agents.
    /// </summary>
    public string[] Names { get; set; } = [];
}
