using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Makes projects from templates.
/// </summary>
public interface IProjectTemplateService
{
    /// <summary>
    /// Creates a project from a template: its phases, tasks with their work roles, dependencies and budget, then works
    /// out its schedule. The project's own values (name, account, start) come from <paramref name="project"/>.
    /// </summary>
    /// <param name="templateId">The template.</param>
    /// <param name="project">The new project, with its name, account, start and manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CreateProjectAsync(string templateId, Project project, CancellationToken cancellationToken = default);
}
