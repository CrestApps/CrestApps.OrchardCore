using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.A2A.ViewModels;

/// <summary>
/// The agents the A2A host exposes, as the settings page edits them.
/// </summary>
public class A2AHostSettingsViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether every agent is exposed.
    /// </summary>
    public bool ExposeAllAgents { get; set; }

    /// <summary>
    /// Gets or sets the names of the agents ticked.
    /// </summary>
    public string[] SelectedAgentNames { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the user may change <see cref="ExposeAllAgents"/>.
    /// </summary>
    [BindNever]
    public bool CanExposeAllAgents { get; set; }

    /// <summary>
    /// Gets or sets the agent profiles to pick from.
    /// </summary>
    [BindNever]
    public A2AHostAgentEntry[] Agents { get; set; } = [];
}

/// <summary>
/// An agent profile on the A2A host settings page.
/// </summary>
public class A2AHostAgentEntry
{
    /// <summary>
    /// Gets or sets the technical name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the agent is exposed.
    /// </summary>
    public bool IsSelected { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the editor may not use the agent, so they can't tick or untick it.
    /// </summary>
    public bool IsLocked { get; set; }
}
