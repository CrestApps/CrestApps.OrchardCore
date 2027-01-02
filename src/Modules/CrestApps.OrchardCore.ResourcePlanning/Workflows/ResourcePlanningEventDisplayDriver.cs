using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Shows a Resource Planning event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ResourcePlanningEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ResourcePlanningEventActivity
{
}
