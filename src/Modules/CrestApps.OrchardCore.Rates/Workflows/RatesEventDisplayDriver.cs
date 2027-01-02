using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Shows a Rates event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class RatesEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : RatesEventActivity
{
}
