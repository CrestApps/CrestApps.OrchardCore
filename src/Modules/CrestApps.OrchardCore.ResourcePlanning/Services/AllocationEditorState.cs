namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// What the allocation editor asks besides the allocation itself, for the controller that books it.
/// </summary>
public sealed class AllocationEditorState
{
    /// <summary>
    /// Gets or sets whether the work is given to the person too.
    /// </summary>
    public bool AssignWorkItem { get; set; }
}
