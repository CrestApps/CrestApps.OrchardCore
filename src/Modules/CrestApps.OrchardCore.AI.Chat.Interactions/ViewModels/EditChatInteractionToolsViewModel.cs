using CrestApps.Core.AI.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;

/// <summary>
/// Represents the view model for edit chat interaction tools.
/// </summary>
public class EditChatInteractionToolsViewModel
{
    /// <summary>
    /// Gets or sets the tools.
    /// </summary>
    public Dictionary<string, ToolEntry[]> Tools { get; set; }

    /// <summary>
    /// Gets or sets the names of the ticked tools. Each checkbox posts its tool's name, so a form posts only the ticked
    /// tools, however many tools there are.
    /// </summary>
    public string[] SelectedToolNames { get; set; }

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
    /// Gets the names of the ticked tools: the posted <see cref="SelectedToolNames"/>, or the ticked entries of
    /// <see cref="Tools"/> when a form posts every tool with whether it is ticked.
    /// </summary>
    /// <returns>The names of the ticked tools.</returns>
    public IEnumerable<string> GetSelectedToolNames()
        => SelectedToolNames
        ?? Tools?.Values?.SelectMany(entries => entries ?? []).Where(entry => entry.IsSelected).Select(entry => entry.ItemId)
        ?? [];
}
