using CrestApps.Core.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects.Models;
using OrchardCore;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Creates a project and its tasks in the caller's unit of work: numbers them, checks them with their handlers and adds
/// them, without committing, so a caller inside another command's unit of work never detaches its documents.
/// </summary>
public sealed class ProjectDrafts
{
    private readonly ICatalogManager<Project> _projects;
    private readonly ICatalogManager<ProjectTask> _tasks;
    private readonly INumberSeries _numbers;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectDrafts"/> class.
    /// </summary>
    public ProjectDrafts(ICatalogManager<Project> projects, ICatalogManager<ProjectTask> tasks, INumberSeries numbers)
    {
        _projects = projects;
        _tasks = tasks;
        _numbers = numbers;
    }

    /// <summary>
    /// Creates a project in planning and its tasks, in their order.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="tasks">Its tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    public async Task<ProjectResult<Project>> CreateAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        project.ItemId ??= IdGenerator.GenerateId();
        project.Status = ProjectStatus.Planning;

        if (string.IsNullOrEmpty(project.Number))
        {
            project.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Project, null, cancellationToken)).Text;
        }

        var validation = await _projects.ValidateAsync(project, cancellationToken);

        if (!validation.Succeeded)
        {
            return ProjectResult<Project>.Failure([.. validation.Errors.Select(error => error.ErrorMessage)]);
        }

        await _projects.CreateAsync(project, cancellationToken);

        var order = 0;

        foreach (var task in tasks ?? [])
        {
            // A task built by hand takes the stamps a new one gets (who created it and when).
            if (task.CreatedUtc == default)
            {
                var stamped = await _tasks.NewAsync(cancellationToken: cancellationToken);

                task.CreatedUtc = stamped.CreatedUtc;
                task.OwnerId ??= stamped.OwnerId;
                task.Author ??= stamped.Author;
            }

            task.ItemId ??= IdGenerator.GenerateId();
            task.ProjectId = project.ItemId;
            task.Order = ++order;
            task.Number ??= (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Task, null, cancellationToken)).Text;

            var taskValidation = await _tasks.ValidateAsync(task, cancellationToken);

            if (!taskValidation.Succeeded)
            {
                return ProjectResult<Project>.Failure([.. taskValidation.Errors.Select(error => error.ErrorMessage)]);
            }

            await _tasks.CreateAsync(task, cancellationToken);
        }

        return ProjectResult<Project>.Success(project);
    }
}
