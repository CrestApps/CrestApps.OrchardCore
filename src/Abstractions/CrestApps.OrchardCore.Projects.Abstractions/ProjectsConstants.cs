namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// The constants of the Projects module.
/// </summary>
public static class ProjectsConstants
{
    /// <summary>
    /// The YesSql collection projects, tasks, types, templates and change orders are kept in.
    /// </summary>
    public const string CollectionName = "Projects";

    /// <summary>
    /// The most phases a project holds (decision D-08): phases live inside the project document.
    /// </summary>
    public const int MaxPhases = 50;

    /// <summary>
    /// The deepest phases nest, counting the top level as one.
    /// </summary>
    public const int MaxPhaseDepth = 5;

    /// <summary>
    /// The most baselines a project keeps.
    /// </summary>
    public const int MaxBaselines = 10;

    /// <summary>
    /// The share of the budget, in percent, at which a project tells its observers by default.
    /// </summary>
    public const int DefaultBudgetThresholdPercent = 80;

    /// <summary>
    /// The Time Tracker source of time logged on a project task; the source ref is the task's record
    /// (<c>ProjectTask:{id}</c>).
    /// </summary>
    public const string TimeSource = "ProjectTask";

    /// <summary>
    /// The prefix of the distributed lock a project's schedule, budget and status are changed under.
    /// </summary>
    public const string LockPrefix = "Projects.Project.";

    /// <summary>
    /// The board source of project tasks.
    /// </summary>
    public const string BoardSource = "ProjectTask";

    /// <summary>
    /// The record kinds of Projects, for references to its records.
    /// </summary>
    public static class RecordKinds
    {
        /// <summary>A project.</summary>
        public const string Project = "Project";

        /// <summary>A task of a project, milestones included.</summary>
        public const string ProjectTask = "ProjectTask";

        /// <summary>A change order.</summary>
        public const string ChangeOrder = "ChangeOrder";

        /// <summary>A project template.</summary>
        public const string ProjectTemplate = "ProjectTemplate";

        /// <summary>A project type.</summary>
        public const string ProjectType = "ProjectType";
    }

    /// <summary>
    /// The names of the recipe and deployment steps.
    /// </summary>
    public static class RecipeSteps
    {
        /// <summary>Projects, with their phases, budget lines and baselines.</summary>
        public const string Projects = "Projects";

        /// <summary>Project tasks and milestones.</summary>
        public const string ProjectTasks = "ProjectTasks";

        /// <summary>Project types.</summary>
        public const string ProjectTypes = "ProjectTypes";

        /// <summary>Project templates.</summary>
        public const string ProjectTemplates = "ProjectTemplates";

        /// <summary>Change orders.</summary>
        public const string ChangeOrders = "ChangeOrders";
    }

    /// <summary>
    /// The number series of Projects.
    /// </summary>
    public static class NumberSeries
    {
        /// <summary>Project numbers, such as PRJ-00042.</summary>
        public const string Project = "Projects.Project";

        /// <summary>Task numbers, such as T-00042.</summary>
        public const string Task = "Projects.Task";

        /// <summary>Change order numbers, such as CO-00042.</summary>
        public const string ChangeOrder = "Projects.ChangeOrder";
    }

    /// <summary>
    /// The approval types Projects registers with Approvals.
    /// </summary>
    public static class ApprovalTypes
    {
        /// <summary>A change order of a project's scope, effort and budget.</summary>
        public const string ChangeOrder = "ChangeOrder";
    }

    /// <summary>
    /// Why the scheduler refused a network. The codes are part of the API and the golden fixtures, so they never
    /// change.
    /// </summary>
    public static class ScheduleErrors
    {
        /// <summary>The dependencies go round in a circle.</summary>
        public const string Cycle = "cycle";

        /// <summary>A task is pinned before the project starts.</summary>
        public const string PinBeforeProjectStart = "pin-before-project-start";

        /// <summary>A task lasts less than nothing.</summary>
        public const string NegativeDuration = "negative-duration";

        /// <summary>A dependency names a task the network doesn't have.</summary>
        public const string UnknownPredecessor = "unknown-predecessor";

        /// <summary>Two tasks have the same id.</summary>
        public const string DuplicateTaskId = "duplicate-task-id";

        /// <summary>A dependency has a type the scheduler doesn't know.</summary>
        public const string UnknownDependencyType = "unknown-dependency-type";
    }

    /// <summary>
    /// What keeps a project from closing (plan M11 D rule 6). The codes are kept with an override, so they never change.
    /// </summary>
    public static class CloseBlockers
    {
        /// <summary>A task is neither completed nor cancelled.</summary>
        public const string OpenTasks = "open-tasks";

        /// <summary>Time logged on the project is not approved yet.</summary>
        public const string UnapprovedTime = "unapproved-time";

        /// <summary>Billable work of the project is not invoiced yet.</summary>
        public const string UnbilledItems = "unbilled-items";
    }

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Projects: projects, phases, tasks, dependencies, the schedule, budgets, baselines and change orders.
        /// </summary>
        public const string Projects = "CrestApps.OrchardCore.Projects";

        /// <summary>
        /// Project templates, projects made from them, and accepted estimates turned into projects.
        /// </summary>
        public const string Templates = "CrestApps.OrchardCore.Projects.Templates";

        /// <summary>
        /// The bridge to Agreements and Invoicing: a fixed-price project's milestones billed through its agreement.
        /// </summary>
        public const string Billing = "CrestApps.OrchardCore.Projects.Billing";

        /// <summary>
        /// The projects of a customer's accounts in the client portal: status, milestones and change orders to approve.
        /// </summary>
        public const string Portal = "CrestApps.OrchardCore.Projects.Portal";

        /// <summary>
        /// The projects JSON API, <c>api/projects/v1</c>: projects, tasks and the time on them, with the caller's
        /// project scope.
        /// </summary>
        public const string Api = "CrestApps.OrchardCore.Projects.Api";
    }
}
