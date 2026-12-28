namespace CrestApps.OrchardCore.AI.A2A.Models;

/// <summary>
/// The agents the site's A2A host exposes. None are exposed until an administrator picks them.
/// </summary>
public sealed class A2AHostSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether every agent profile is exposed, now and in the future. Only a user who may
    /// pick every AI tool can change it.
    /// </summary>
    public bool ExposeAllAgents { get; set; }

    /// <summary>
    /// Gets or sets the technical names of the agent profiles exposed when <see cref="ExposeAllAgents"/> is off.
    /// </summary>
    public IList<string> Agents { get; set; } = [];

    /// <summary>
    /// Gets or sets the role the settings key acts as, or <see langword="null"/> for a visitor, the default.
    /// </summary>
    public string KeyRoleName { get; set; }
}
