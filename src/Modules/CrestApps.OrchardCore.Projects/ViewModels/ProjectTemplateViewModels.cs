using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The general card of the template editor.
/// </summary>
public class ProjectTemplateViewModel
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the project type of the projects made from it.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets how projects made from it are billed.</summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>Gets or sets whether the template can be chosen.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets the types to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Types { get; set; } = [];
}

/// <summary>
/// The tasks card of the template editor: the tasks, then empty rows to add more.
/// </summary>
public class ProjectTemplateTasksViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public List<ProjectTemplateTaskRow> Tasks { get; set; } = [];

    /// <summary>Gets or sets the dependencies, one row per task and predecessor.</summary>
    public List<ProjectTemplateDependencyRow> Dependencies { get; set; } = [];

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];

    /// <summary>Gets or sets the work roles to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> WorkRoles { get; set; } = [];
}

/// <summary>
/// A task row of the template editor. A template names work roles, never people.
/// </summary>
public class ProjectTemplateTaskRow
{
    /// <summary>Gets or sets the task's id in the template; empty for a new row.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the title; a row without one is left out.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the duration in working hours; 0 is a milestone.</summary>
    public decimal DurationHours { get; set; }

    /// <summary>Gets or sets the estimated effort in hours.</summary>
    public decimal EstimateHours { get; set; }

    /// <summary>Gets or sets whether an achieved milestone bills its agreement milestone.</summary>
    public bool BillingTrigger { get; set; }
}

/// <summary>
/// A dependency row of the template editor: a task, one task it depends on, how, and the lag. A task has as many rows
/// as it has predecessors.
/// </summary>
public class ProjectTemplateDependencyRow
{
    /// <summary>Gets or sets the task that waits, by its id in the template.</summary>
    public string TaskId { get; set; }

    /// <summary>Gets or sets the task it depends on, by its id in the template.</summary>
    public string PredecessorId { get; set; }

    /// <summary>Gets or sets how it depends on it.</summary>
    public ProjectDependencyType Type { get; set; }

    /// <summary>Gets or sets the lag, in working hours.</summary>
    public decimal LagHours { get; set; }
}

/// <summary>
/// The budget card of the project and template editors: the lines, then empty rows to add more.
/// </summary>
public class ProjectBudgetLinesViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public List<ProjectBudgetRow> Lines { get; set; } = [];

    /// <summary>Gets or sets the share of the budget, in percent, at which the project's observers are told.</summary>
    public int BudgetThresholdPercent { get; set; }

    /// <summary>Gets or sets whether the threshold is shown (projects have one, templates don't).</summary>
    [BindNever]
    public bool ShowThreshold { get; set; }

    /// <summary>Gets or sets the currency, shown beside the amounts.</summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];
}

/// <summary>
/// A budget row of the editor.
/// </summary>
public class ProjectBudgetRow
{
    /// <summary>Gets or sets the line's id; empty for a new row.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets the category.</summary>
    public ProjectCostCategory Category { get; set; }

    /// <summary>Gets or sets what the line covers; a row without hours or an amount is left out.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the hours.</summary>
    public decimal Hours { get; set; }

    /// <summary>Gets or sets the amount, at cost.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the change order that made the line, kept as it is.</summary>
    public string ChangeOrderId { get; set; }
}

/// <summary>
/// The form that logs time on a project task.
/// </summary>
public class ProjectTaskTimeViewModel
{
    /// <summary>Gets or sets the day, in the viewer's time zone.</summary>
    public DateOnly Date { get; set; }

    /// <summary>Gets or sets the start, in the viewer's time zone.</summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>Gets or sets the hours.</summary>
    public decimal Hours { get; set; }

    /// <summary>Gets or sets the Time Tracker stage.</summary>
    public string StageId { get; set; }

    /// <summary>Gets or sets what was done.</summary>
    public string Note { get; set; }

    /// <summary>Gets or sets the task.</summary>
    [BindNever]
    public ProjectTask Task { get; set; }

    /// <summary>Gets or sets the project.</summary>
    [BindNever]
    public Project Project { get; set; }

    /// <summary>Gets or sets the stages to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Stages { get; set; } = [];
}
