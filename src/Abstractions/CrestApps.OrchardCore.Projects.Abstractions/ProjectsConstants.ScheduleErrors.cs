namespace CrestApps.OrchardCore.Projects;

static partial class ProjectsConstants
{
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
}
