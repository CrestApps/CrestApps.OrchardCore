using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Shows a change event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ChangeEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ChangeEventActivity
{
}
