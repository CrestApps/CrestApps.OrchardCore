using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Tickets.Workflows;

/// <summary>
/// Shows a service desk record event in the workflow editor; it has nothing to set.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class TicketRecordEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : TicketRecordEventActivity
{
}
