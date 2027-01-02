using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Shows an RMM event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class RmmEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : RmmEventActivity
{
}
