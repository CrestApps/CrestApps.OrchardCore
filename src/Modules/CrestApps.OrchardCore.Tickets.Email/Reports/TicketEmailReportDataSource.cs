using System.Linq.Expressions;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Email.Reports;

/// <summary>
/// A data set of the Ticket E-mail data source.
/// </summary>
public interface ITicketEmailReportDataSet : IRecordDataSet
{
}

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

/// <summary>
/// One row per e-mail address mapped to a desk.
/// </summary>
public sealed class TicketEmailAddressesDataSet : IndexedReportDataSet<TicketEmailAddress, TicketEmailAddressIndex>, ITicketEmailReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "TicketEmailAddresses";

    /// <summary>
    /// The field of the mapping's id.
    /// </summary>
    public const string MappingIdField = "MappingId";

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailAddressesDataSet"/> class.
    /// </summary>
    public TicketEmailAddressesDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<TicketEmailAddressesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Ticket e-mail addresses"], stringLocalizer["One row per e-mail address mapped to a desk: the address, the desk, the ticket type, whether unknown senders become contacts, and whether it is on."]),
            session,
            authorizationService,
            TicketsConstants.CollectionName,
            TicketsPermissions.ManageTicketSettings)
    {
        var S = stringLocalizer;
        var mapping = S["Ticket e-mail address"].Value;

        AddField(MappingIdField, S["Mapping ID"], DataFieldType.Text, row => row.ItemId, mapping).Identifier();
        AddField(nameof(TicketEmailAddress.Name), S["Name"], DataFieldType.Text, row => row.Name, mapping);
        AddField(nameof(TicketEmailAddress.AddressId), S["Address ID"], DataFieldType.Text, row => row.AddressId, mapping);
        AddField(nameof(TicketEmailAddress.DeskId), S["Desk ID"], DataFieldType.Text, row => row.DeskId, mapping);
        AddField(nameof(TicketEmailAddress.TicketType), S["Ticket type"], DataFieldType.Text, row => row.TicketType, mapping);
        AddField(nameof(TicketEmailAddress.CreateContacts), S["Makes contacts"], DataFieldType.Boolean, row => row.CreateContacts, mapping);
        AddField(nameof(TicketEmailAddress.Enabled), S["On"], DataFieldType.Boolean, row => row.Enabled, mapping);
        AddField(nameof(TicketEmailAddress.CreatedUtc), S["Created"], DataFieldType.DateTime, row => row.CreatedUtc, mapping);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<TicketEmailAddressIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<TicketEmailAddressIndex, string>>>(StringComparer.Ordinal)
        {
            [MappingIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<TicketEmailAddressIndex> columns)
        => columns.Text(nameof(TicketEmailAddress.Name), nameof(TicketEmailAddressIndex.Name));
}
