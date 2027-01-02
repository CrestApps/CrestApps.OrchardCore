using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// Shows a delegation event in the workflow editor; it has nothing to set.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ApprovalDelegationEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ApprovalDelegationEventActivity
{
}
