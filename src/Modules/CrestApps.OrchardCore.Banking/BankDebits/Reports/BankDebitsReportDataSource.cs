using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Reports;

/// <summary>
/// The Bank debits data source.
/// </summary>
public sealed class BankDebitsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IBankDebitsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public BankDebitsReportDataSource(IEnumerable<IBankDebitsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <inheritdoc />
    public static string Name => "BankDebits";

    /// <inheritdoc />
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<BankDebitsReportDataSource>("Bank debits");

    /// <inheritdoc />
    public static LocalizationSource Description { get; } = LocalizationSource.Create<BankDebitsReportDataSource>("The money collected from customers' bank accounts: every debit, its status, return code and dates.");

    /// <inheritdoc />
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
