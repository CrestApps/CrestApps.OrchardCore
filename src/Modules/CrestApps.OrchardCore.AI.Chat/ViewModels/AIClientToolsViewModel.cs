namespace CrestApps.OrchardCore.AI.Chat.ViewModels;

/// <summary>
/// Whether a chat profile offers the model the tools an AG-UI client declares and runs itself.
/// </summary>
public class AIClientToolsViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether the tools a client declares are offered to the model.
    /// </summary>
    public bool AllowClientTools { get; set; }
}
