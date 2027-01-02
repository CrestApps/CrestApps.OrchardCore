using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AccountingSync.Reports;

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
