using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Core.ViewModels;

/// <summary>
/// Represents the view model used to select the AI tool instances available to a resource.
/// </summary>
public class EditToolInstancesViewModel
{
    /// <summary>
    /// Gets or sets the selectable tool instances.
    /// </summary>
    public ToolInstanceEntry[] Instances { get; set; }

    /// <summary>
    /// Gets or sets the names of the tool instances someone with more access chose. They stay when the user saves, and the
    /// editor shows them without letting the user change them.
    /// </summary>
    [BindNever]
    public string[] KeptInstanceNames { get; set; } = [];
}
