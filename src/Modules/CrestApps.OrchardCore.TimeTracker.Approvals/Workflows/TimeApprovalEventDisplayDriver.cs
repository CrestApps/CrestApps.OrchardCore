using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

/// <summary>
/// Shows a time approval event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class TimeApprovalEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : TimeApprovalEventActivity
{
}
