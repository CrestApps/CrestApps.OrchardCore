using CrestApps.Core.AI.Models;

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
    /// Gets the names of the ticked tools: the posted <see cref="SelectedToolNames"/>, or the ticked entries of
    /// <see cref="Tools"/> when a form posts every tool with whether it is ticked.
    /// </summary>
    /// <returns>The names of the ticked tools.</returns>
    public IEnumerable<string> GetSelectedToolNames()
        => SelectedToolNames
        ?? Tools?.Values?.SelectMany(entries => entries ?? []).Where(entry => entry.IsSelected).Select(entry => entry.ItemId)
        ?? [];
}
