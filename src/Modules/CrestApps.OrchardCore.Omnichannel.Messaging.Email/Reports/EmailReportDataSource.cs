using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Reports;

/// <summary>
/// The Email data source, for reports and data pipelines: the inbound quarantine. Its rows hold senders and subjects, so
/// it needs the permission to manage the addresses, as the quarantine list does.
/// </summary>
public sealed class EmailReportDataSource : RecordDataSource, IDataSource
{
    private readonly IEmailReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public EmailReportDataSource(IEnumerable<IEmailReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Email";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<EmailReportDataSource>("Email");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<EmailReportDataSource>("The inbound emails held in the quarantine, with their cause and what became of them.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
