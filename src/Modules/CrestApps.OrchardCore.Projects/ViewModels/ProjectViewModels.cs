using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The general card of the project editor.
/// </summary>
public class ProjectViewModel
{
    /// <summary>Gets or sets the number, shown once given.</summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the project type.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the account's name, for the selector.</summary>
    [BindNever]
    public string AccountName { get; set; }

    /// <summary>Gets or sets how the project is billed.</summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>Gets or sets the currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the currencies to choose from; <see langword="null"/> when there is no managed currency.</summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; }

    /// <summary>Gets or sets the agreement the work is charged to.</summary>
    public string AgreementId { get; set; }

    /// <summary>Gets or sets the health.</summary>
    public ProjectHealth Health { get; set; }

    /// <summary>Gets or sets why the health is what it is.</summary>
    public string HealthComment { get; set; }

    /// <summary>Gets or sets the types to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Types { get; set; } = [];
}

/// <summary>
/// The schedule and team card of the project editor.
/// </summary>
public class ProjectScheduleTeamViewModel
{
    /// <summary>Gets or sets the start day.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the target end day.</summary>
    public DateOnly? TargetEndDate { get; set; }

    /// <summary>Gets or sets the Business Hours schedule.</summary>
    public string HoursScheduleId { get; set; }

    /// <summary>Gets or sets the manager.</summary>
    public string ManagerUserId { get; set; }

    /// <summary>Gets or sets the team.</summary>
    public string[] TeamUserIds { get; set; } = [];

    /// <summary>Gets or sets the schedules to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Schedules { get; set; } = [];
}

/// <summary>
/// The phases card of the project editor: the phases, then empty rows to add more.
/// </summary>
public class ProjectPhasesViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public List<ProjectPhaseRow> Phases { get; set; } = [];
}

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

/// <summary>
/// The editor of a project task.
/// </summary>
public class ProjectTaskViewModel
{
    /// <summary>Gets or sets the number, shown once given.</summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets whether it is a milestone.</summary>
    public bool IsMilestone { get; set; }

    /// <summary>Gets or sets the duration, in hours of working time.</summary>
    public decimal DurationHours { get; set; }

    /// <summary>Gets or sets the estimated effort, in hours.</summary>
    public decimal EstimateHours { get; set; }

    /// <summary>Gets or sets the effort still to do, in hours.</summary>
    public decimal RemainingHours { get; set; }

    /// <summary>Gets or sets the assignee.</summary>
    public string AssigneeUserId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the pinned start, local to the viewer.</summary>
    public DateTime? PinnedStart { get; set; }

    /// <summary>Gets or sets whether an achieved milestone bills its agreement milestone.</summary>
    public bool BillingTrigger { get; set; }

    /// <summary>Gets or sets the dependencies, then empty rows to add more.</summary>
    public List<ProjectDependencyRow> Dependencies { get; set; } = [];

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];

    /// <summary>Gets or sets the work roles to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> WorkRoles { get; set; } = [];

    /// <summary>Gets or sets the other tasks of the project, to depend on.</summary>
    [BindNever]
    public IList<SelectListItem> Tasks { get; set; } = [];
}

/// <summary>
/// The actions of a task's row in the task list.
/// </summary>
public class ProjectTaskActionsViewModel
{
    /// <summary>Gets or sets the task.</summary>
    public ProjectTask Task { get; set; }

    /// <summary>Gets or sets whether the viewer may log time on it.</summary>
    public bool CanLogTime { get; set; }
}

/// <summary>
/// A dependency row of the task editor.
/// </summary>
public class ProjectDependencyRow
{
    /// <summary>Gets or sets the task depended on; a row without one is left out.</summary>
    public string PredecessorTaskId { get; set; }

    /// <summary>Gets or sets the type.</summary>
    public ProjectDependencyType Type { get; set; }

    /// <summary>Gets or sets the lag, in hours of working time; negative is a lead.</summary>
    public decimal LagHours { get; set; }
}

/// <summary>
/// The editor of a project type.
/// </summary>
public class ProjectTypeViewModel
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets how new projects of the type are billed.</summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>Gets or sets the default template.</summary>
    public string DefaultTemplateId { get; set; }

    /// <summary>Gets or sets whether the type can be chosen.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets the templates to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Templates { get; set; } = [];
}

/// <summary>
/// The project list.
/// </summary>
public class ProjectListViewModel
{
    /// <summary>Gets or sets the search text.</summary>
    public string Search { get; set; }

    /// <summary>Gets or sets the status filter.</summary>
    public ProjectStatus? Status { get; set; }

    /// <summary>Gets or sets whether to show only the viewer's own projects.</summary>
    public bool Mine { get; set; }

    /// <summary>Gets or sets the rows.</summary>
    [BindNever]
    public AdminListContext List { get; set; }

    /// <summary>Gets or sets whether the viewer may add projects.</summary>
    [BindNever]
    public bool CanCreate { get; set; }

    /// <summary>Gets or sets the templates new projects can be made from.</summary>
    [BindNever]
    public IReadOnlyList<ProjectTemplate> Templates { get; set; } = [];
}

/// <summary>
/// The page of a project.
/// </summary>
public class ProjectPageViewModel
{
    /// <summary>Gets or sets the project.</summary>
    public Project Project { get; set; }

    /// <summary>Gets or sets the tab shown.</summary>
    public string Tab { get; set; }

    /// <summary>Gets or sets the tasks.</summary>
    public IReadOnlyList<ProjectTask> Tasks { get; set; } = [];

    /// <summary>Gets or sets the rows of the task list.</summary>
    public AdminListContext TaskList { get; set; }

    /// <summary>Gets or sets the account's name.</summary>
    public string AccountName { get; set; }

    /// <summary>Gets or sets the type's name.</summary>
    public string TypeName { get; set; }

    /// <summary>Gets or sets the names of the people on the project, by user id.</summary>
    public IReadOnlyDictionary<string, string> UserNames { get; set; } = new Dictionary<string, string>();

    /// <summary>Gets or sets whether the viewer may change the project.</summary>
    public bool CanEdit { get; set; }

    /// <summary>Gets or sets whether the viewer may see its money.</summary>
    public bool CanViewFinancials { get; set; }

    /// <summary>Gets or sets the statuses the project may move to.</summary>
    public IReadOnlyList<ProjectStatus> NextStatuses { get; set; } = [];

    /// <summary>Gets or sets what keeps it from closing.</summary>
    public IReadOnlyList<ProjectCloseBlocker> CloseBlockers { get; set; } = [];

    /// <summary>Gets or sets the sections other features add to the page, by tab.</summary>
    public IReadOnlyList<ProjectPageSection> Sections { get; set; } = [];

    /// <summary>Gets or sets the budget against the actuals, for those who may see the money.</summary>
    public ProjectBudgetSummary Budget { get; set; }

    /// <summary>Gets or sets the rows of the change order list.</summary>
    public AdminListContext ChangeOrderList { get; set; }

    /// <summary>Gets or sets whether the viewer may approve change orders.</summary>
    public bool CanApproveChangeOrders { get; set; }
}

/// <summary>
/// A tab another feature adds to the project page.
/// </summary>
/// <param name="Name">The tab's id.</param>
/// <param name="Title">The tab's title.</param>
/// <param name="Shape">The shape it shows.</param>
public sealed record ProjectPageSection(string Name, string Title, object Shape);

/// <summary>
/// One row of the phases editor, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record ProjectPhaseRowEditor(string Prefix, string Key, ProjectPhaseRow Row, ProjectPhasesViewModel Editor);

/// <summary>
/// One row of the budget editor, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record ProjectBudgetRowEditor(string Prefix, string Key, ProjectBudgetRow Row, ProjectBudgetLinesViewModel Editor);

/// <summary>
/// One row of a project template's tasks editor, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record ProjectTemplateTaskRowEditor(string Prefix, string Key, ProjectTemplateTaskRow Row, ProjectTemplateTasksViewModel Editor);

/// <summary>
/// One dependency row of a project template's tasks editor, as its partial draws it for a saved row and for the add
/// button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record ProjectTemplateDependencyRowEditor(string Prefix, string Key, ProjectTemplateDependencyRow Row, ProjectTemplateTasksViewModel Editor);

/// <summary>
/// One row of a task's dependencies, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record ProjectDependencyRowEditor(string Prefix, string Key, ProjectDependencyRow Row, ProjectTaskViewModel Editor);
