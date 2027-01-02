namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// A phase row of the editor.
/// </summary>
public class ProjectPhaseRow
{
    /// <summary>Gets or sets the phase's id; empty for a new row.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the name; a row without one is left out.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the parent phase.</summary>
    public string ParentPhaseId { get; set; }

    /// <summary>Gets or sets the order.</summary>
    public int Order { get; set; }

    /// <summary>Gets or sets whether the phase is completed.</summary>
    public bool Completed { get; set; }
}
