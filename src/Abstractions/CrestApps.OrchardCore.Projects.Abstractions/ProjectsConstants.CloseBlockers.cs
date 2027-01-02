namespace CrestApps.OrchardCore.Projects;

static partial class ProjectsConstants
{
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
}
