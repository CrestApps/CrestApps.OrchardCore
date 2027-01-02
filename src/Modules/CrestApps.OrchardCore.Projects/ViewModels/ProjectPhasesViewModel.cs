namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The phases card of the project editor: the phases, then empty rows to add more.
/// </summary>
public class ProjectPhasesViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public List<ProjectPhaseRow> Phases { get; set; } = [];
}
