namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// The projects a user may see.
/// </summary>
public sealed class ProjectScope
{
    /// <summary>
    /// Gets or sets whether the user sees every project.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the user.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the projects the user manages or is on the team of, when <see cref="All"/> is <see langword="false"/>.
    /// </summary>
    public IReadOnlyCollection<string> ProjectIds { get; set; } = [];

    /// <summary>
    /// Gets whether the scope lets the user see a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <returns>Whether it does.</returns>
    public bool Allows(string projectId)
        => !string.IsNullOrEmpty(projectId) && (All || ProjectIds.Contains(projectId, StringComparer.Ordinal));
}
