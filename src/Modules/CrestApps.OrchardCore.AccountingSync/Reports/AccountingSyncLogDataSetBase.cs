using System.Linq.Expressions;
using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AccountingSync.Reports;

public abstract class AccountingSyncLogDataSetBase : IndexedReportDataSet<AccountingSyncEntry, AccountingSyncEntryIndex>, IAccountingSyncReportDataSet
{
    public const string EntryIdField = "EntryId";

    public const string CreatedUtcField = "Queued";

    protected AccountingSyncLogDataSetBase(DataSetDescriptor descriptor, ISession session, IAuthorizationService authorizationService, Permission permission, IStringLocalizer S)
        : base(descriptor, session, authorizationService, AccountingSyncConstants.LogCollectionName, permission)
    {
        var entry = S["Entry"].Value;

        AddField(EntryIdField, S["Entry ID"], DataFieldType.Text, row => row.ItemId, entry).Identifier();
        AddField(nameof(AccountingSyncEntry.ProviderName), S["Accounting package"], DataFieldType.Text, row => row.ProviderName, entry);
        AddField(nameof(AccountingSyncEntry.Direction), S["Direction"], DataFieldType.Text, row => row.Direction.ToString(), entry);
        AddField(nameof(AccountingSyncEntry.Kind), S["Kind"], DataFieldType.Text, row => row.Kind, entry).Description = S["Invoice, CreditNote, Payment (a payment check) or DeferredRevenueRelease."].Value;
        AddField(nameof(AccountingSyncEntry.LocalId), S["Site record ID"], DataFieldType.Text, row => row.LocalId, entry);
        AddField(nameof(AccountingSyncEntry.LocalNumber), S["Site record"], DataFieldType.Text, row => row.LocalNumber, entry);
        AddField(nameof(AccountingSyncEntry.ExternalId), S["Package record ID"], DataFieldType.Text, row => row.ExternalId, entry);
        AddField(nameof(AccountingSyncEntry.ExternalNumber), S["Package record"], DataFieldType.Text, row => row.ExternalNumber, entry);
        AddField(nameof(AccountingSyncEntry.Status), S["State"], DataFieldType.Text, row => row.Status.ToString(), entry).Description = S["Pending (queued or waiting to retry), Claimed (being sent), Completed or DeadLettered (failed)."].Value;
        AddField(nameof(AccountingSyncEntry.AttemptCount), S["Attempts"], DataFieldType.Integer, row => row.AttemptCount, entry);
        AddField(CreatedUtcField, S["Queued"], DataFieldType.DateTime, row => row.CreatedUtc, entry);
        AddField(nameof(AccountingSyncEntry.CompletedUtc), S["Done"], DataFieldType.DateTime, row => row.CompletedUtc, entry);
        AddField(nameof(AccountingSyncEntry.LastError), S["Last error"], DataFieldType.Text, row => row.LastError, entry);
        AddField(nameof(AccountingSyncEntry.Message), S["Message"], DataFieldType.Text, row => row.Message, entry);
    }

    protected override IReadOnlyDictionary<string, Expression<Func<AccountingSyncEntryIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AccountingSyncEntryIndex, string>>>(StringComparer.Ordinal)
        {
            [EntryIdField] = index => index.ItemId,
        };

    protected override (string Field, Expression<Func<AccountingSyncEntryIndex, DateTime>> Column)? DateColumn
        => (CreatedUtcField, index => index.CreatedUtc);

    protected override void DescribeColumns(ReportIndexConditions<AccountingSyncEntryIndex> columns)
    {
        columns.Text(nameof(AccountingSyncEntry.ProviderName), nameof(AccountingSyncEntryIndex.ProviderName));
        columns.Text(nameof(AccountingSyncEntry.Kind), nameof(AccountingSyncEntryIndex.Kind));
        columns.Text(nameof(AccountingSyncEntry.LocalId), nameof(AccountingSyncEntryIndex.LocalId));
        columns.Text(nameof(AccountingSyncEntry.ExternalId), nameof(AccountingSyncEntryIndex.ExternalId));
    }
}
