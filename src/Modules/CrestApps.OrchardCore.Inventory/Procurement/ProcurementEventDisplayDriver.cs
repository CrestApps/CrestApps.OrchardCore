using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Shows a procurement event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ProcurementEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ProcurementEventActivity
{
}
