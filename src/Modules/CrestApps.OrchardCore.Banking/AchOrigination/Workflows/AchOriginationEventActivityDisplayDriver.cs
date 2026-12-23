using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Shows an ACH Origination event in the workflow editor. The events have no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AchOriginationEventActivityDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AchOriginationEventActivity
{
}
