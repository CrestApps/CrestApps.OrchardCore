namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A person on a project.
/// </summary>
public sealed class ProjectMember
{
    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the work role the person fills on the project, or <see langword="null"/>.
    /// </summary>
    public string WorkRoleId { get; set; }
}
