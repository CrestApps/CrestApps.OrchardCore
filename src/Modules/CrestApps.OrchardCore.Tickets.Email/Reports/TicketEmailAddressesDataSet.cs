using System.Linq.Expressions;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Email.Reports;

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
