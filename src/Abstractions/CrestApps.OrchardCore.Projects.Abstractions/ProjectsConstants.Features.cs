namespace CrestApps.OrchardCore.Projects;

static partial class ProjectsConstants
{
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
