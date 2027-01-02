using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A plan new projects are made from: phases, tasks with the work roles they need (never people, plan M11 D rule 7),
/// their dependencies and the budget.
/// </summary>
public sealed class ProjectTemplate : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what projects made from the template deliver.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the project type of the projects made from it, or <see langword="null"/>.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets how projects made from it are billed.
    /// </summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>
    /// Gets or sets the phases.
    /// </summary>
    public List<ProjectPhase> Phases { get; set; } = [];

    /// <summary>
    /// Gets or sets the tasks.
    /// </summary>
    public List<ProjectTemplateTask> Tasks { get; set; } = [];

    /// <summary>
    /// Gets or sets the budget.
    /// </summary>
    public List<ProjectBudgetLine> BudgetLines { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the template can be chosen for new projects.
    /// </summary>
    public bool Active { get; set; } = true;

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
