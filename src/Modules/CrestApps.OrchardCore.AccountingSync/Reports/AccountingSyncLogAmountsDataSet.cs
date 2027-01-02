using CrestApps.OrchardCore.AccountingSync.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AccountingSync.Reports;

public sealed class AccountingSyncLogAmountsDataSet : AccountingSyncLogDataSetBase
{
    public const string DataSetName = "SyncLogAmounts";

    public AccountingSyncLogAmountsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<AccountingSyncLogAmountsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Sync log with amounts"], stringLocalizer["The sync log with the amount and currency of each entry: the total of a document, the payments a check recorded, the revenue a release moved. Only for people who may see the accounting amounts."]),
            session,
            authorizationService,
            AccountingSyncPermissions.ViewAccountingFinancials,
            stringLocalizer)
    {
        var S = stringLocalizer;
        var amounts = S["Amounts"].Value;

        AddField(nameof(AccountingSyncEntry.Amount), S["Amount"], DataFieldType.Decimal, row => row.Amount, amounts);
        AddField(nameof(AccountingSyncEntry.Currency), S["Currency"], DataFieldType.Text, row => row.Currency, amounts);

        CompleteDescription();
    }
}
