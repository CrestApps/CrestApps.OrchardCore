namespace CrestApps.OrchardCore.Projects;

static partial class ProjectsConstants
{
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
}
