using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Shows a Tickets E-mail event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class TicketEmailEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : TicketEmailEventActivity
{
}
