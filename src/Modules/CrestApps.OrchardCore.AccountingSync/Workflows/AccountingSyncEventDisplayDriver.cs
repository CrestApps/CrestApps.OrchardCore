using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

public sealed class AccountingSyncEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AccountingSyncEventActivity
{
}
