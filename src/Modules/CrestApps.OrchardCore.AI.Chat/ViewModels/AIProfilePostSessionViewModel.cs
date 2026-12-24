using CrestApps.Core.AI.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Chat.ViewModels;

/// <summary>
/// Represents the view model for AI profile post session.
/// </summary>
public class AIProfilePostSessionViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether enable post session processing.
    /// </summary>
    public bool EnablePostSessionProcessing { get; set; }

    /// <summary>
    /// Gets or sets the tasks.
    /// </summary>
    public List<PostSessionTaskViewModel> Tasks { get; set; } = [];

    /// <summary>
    /// Gets or sets the post session tools.
    /// </summary>
    public Dictionary<string, PostSessionToolEntry[]> PostSessionTools { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the ticked tools. Each checkbox posts its tool's name, so a form posts only the ticked
    /// tools, however many tools there are.
    /// </summary>
    public string[] SelectedPostSessionToolNames { get; set; }

    /// <summary>
    /// Gets the names of the ticked tools: the posted <see cref="SelectedPostSessionToolNames"/>, or the ticked entries of
    /// <see cref="PostSessionTools"/> when a form posts every tool with whether it is ticked.
    /// </summary>
    /// <returns>The names of the ticked tools.</returns>
    public IEnumerable<string> GetSelectedPostSessionToolNames()
        => SelectedPostSessionToolNames
        ?? PostSessionTools?.Values?.SelectMany(entries => entries ?? []).Where(entry => entry.IsSelected).Select(entry => entry.ItemId)
        ?? [];

    /// <summary>
    /// Gets or sets the post session tool instances.
    /// </summary>
    public PostSessionToolInstanceEntry[] PostSessionToolInstances { get; set; } = [];

    /// <summary>
    /// Gets or sets the tools someone with more access chose. They stay when the user saves, and the editor shows them
    /// without letting the user change them.
    /// </summary>
    [BindNever]
    public ToolEntry[] KeptTools { get; set; } = [];

    /// <summary>
    /// Gets or sets the saved tools that can't be picked at all, such as the tool of a feature that is off. They stay when
    /// the user saves, and come back with their feature.
    /// </summary>
    [BindNever]
    public string[] UnavailableToolNames { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may remove the unavailable tools: only a user who may pick every tool. The editor then
    /// shows them ticked, and the ones the user unticks are removed.
    /// </summary>
    [BindNever]
    public bool CanRemoveUnavailableTools { get; set; }

    /// <summary>
    /// Gets or sets the names of the tool instances someone with more access chose. They stay when the user saves.
    /// </summary>
    [BindNever]
    public string[] KeptToolInstanceNames { get; set; } = [];
}

/// <summary>
/// Represents the post session tool entry.
/// </summary>
public class PostSessionToolEntry
{
    /// <summary>
    /// Gets or sets the item id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the display text.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether is selected.
    /// </summary>
    public bool IsSelected { get; set; }
}
