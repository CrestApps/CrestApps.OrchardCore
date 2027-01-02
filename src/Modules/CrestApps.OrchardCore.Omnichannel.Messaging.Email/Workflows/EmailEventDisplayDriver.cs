using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Shows an email channel event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class EmailEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : EmailEventActivity
{
}
