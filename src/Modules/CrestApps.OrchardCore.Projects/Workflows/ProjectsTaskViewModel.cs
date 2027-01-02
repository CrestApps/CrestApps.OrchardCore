namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// The settings of the Projects tasks; each task uses the ones it has.
/// </summary>
public class ProjectsTaskViewModel
{
    /// <summary>Gets or sets the project, by id or number.</summary>
    public string Project { get; set; }

    /// <summary>Gets or sets the project task, by id or number.</summary>
    public string Task { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets a title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets a number of hours.</summary>
    public string Hours { get; set; }

    /// <summary>Gets or sets the name of a new project.</summary>
    public string ProjectName { get; set; }

    /// <summary>Gets or sets a reason.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets a template, by id or name.</summary>
    public string Template { get; set; }

    /// <summary>Gets or sets an account.</summary>
    public string Account { get; set; }

    /// <summary>Gets or sets a start day, yyyy-MM-dd.</summary>
    public string StartDate { get; set; }

    /// <summary>Gets or sets a change order, by id or number.</summary>
    public string ChangeOrder { get; set; }

    /// <summary>Gets or sets a project type, by id or name.</summary>
    public string ProjectType { get; set; }

    /// <summary>Gets or sets whether something is on: true or false.</summary>
    public string Active { get; set; }
}
