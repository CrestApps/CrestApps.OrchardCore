using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AccountingSync.Reports;

public sealed class AccountingSyncLogDataSet : AccountingSyncLogDataSetBase
{
    public const string DataSetName = "SyncLog";

    public AccountingSyncLogDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<AccountingSyncLogDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Sync log"], stringLocalizer["One row per sync log entry: what it is about, the accounting package's record, its state, attempts and times. No amounts."]),
            session,
            authorizationService,
            AccountingSyncPermissions.ViewAccountingSyncLog,
            stringLocalizer)
    {
        CompleteDescription();
    }
}
