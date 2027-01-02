using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Email.Reports;

/// <summary>
/// The Ticket E-mail data source, for reports and data pipelines: the e-mail addresses mapped to desks. It holds setup
/// only, so it needs the permission to manage the service desk's settings.
/// </summary>
public sealed class TicketEmailReportDataSource : RecordDataSource, IDataSource
{
    private readonly ITicketEmailReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public TicketEmailReportDataSource(IEnumerable<ITicketEmailReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "TicketEmail";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<TicketEmailReportDataSource>("Ticket e-mail");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<TicketEmailReportDataSource>("The e-mail addresses whose mail opens and continues tickets, with their desk and ticket type.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
