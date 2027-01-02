using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Shows a Projects event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ProjectsEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ProjectsEventActivity
{
}
