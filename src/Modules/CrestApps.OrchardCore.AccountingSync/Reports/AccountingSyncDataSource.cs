using System.Linq.Expressions;
using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AccountingSync.Reports;

public interface IAccountingSyncReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The sync log as data for reports and data pipelines: what was sent to or read from the accounting package, when, and
/// how it ended. The amounts are a data set of their own, shown only to people who may see the accounting amounts.
/// </summary>
public sealed class AccountingSyncDataSource : RecordDataSource, IDataSource
{
    private readonly IAccountingSyncReportDataSet[] _dataSets;

    public AccountingSyncDataSource(IEnumerable<IAccountingSyncReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    public static string Name => "AccountingSync";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<AccountingSyncDataSource>("Accounting sync");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<AccountingSyncDataSource>("The accounting sync log: each invoice, credit note and prepaid release sent to the accounting package and each payment check, with its state and attempts. Amounts only for people who may see them.");

    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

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
