using System.Linq.Expressions;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Reports;

/// <summary>
/// A data set of the Email data source.
/// </summary>
public interface IEmailReportDataSet : IRecordDataSet
{
}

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

/// <summary>
/// One row per quarantined email: the address it was sent to, the sender, the subject, the cause and what became of it.
/// The body is never in it.
/// </summary>
public sealed class EmailQuarantineDataSet : IndexedReportDataSet<EmailQuarantineItem, EmailQuarantineIndex>, IEmailReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "EmailQuarantine";

    /// <summary>
    /// The field of the quarantined email's id.
    /// </summary>
    public const string QuarantineItemIdField = "QuarantineItemId";

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailQuarantineDataSet"/> class.
    /// </summary>
    public EmailQuarantineDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<EmailQuarantineDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Email quarantine"],
                stringLocalizer["One row per inbound email held in the quarantine: the address it was sent to, the sender, the subject, the cause and whether it was released or dismissed."]),
            session,
            authorizationService,
            EmailChannelConstants.DeliverabilityCollectionName,
            OmnichannelConstants.Permissions.ManageChannelEndpoints)
    {
        var S = stringLocalizer;
        var email = S["Quarantined email"].Value;

        AddField(QuarantineItemIdField, S["Quarantined email ID"], DataFieldType.Text, row => row.ItemId, email).Identifier();
        AddField(nameof(EmailQuarantineItem.AddressId), S["Address ID"], DataFieldType.Text, row => row.AddressId, email);
        AddField(nameof(EmailQuarantineItem.ServiceAddress), S["Address"], DataFieldType.Text, row => row.ServiceAddress, email);
        AddField(nameof(EmailQuarantineItem.Sender), S["Sender"], DataFieldType.Text, row => row.Sender, email);
        AddField(nameof(EmailQuarantineItem.Subject), S["Subject"], DataFieldType.Text, row => row.Subject, email);
        AddField(nameof(EmailQuarantineItem.Cause), S["Cause"], DataFieldType.Text, row => row.Cause, email).Description = S["SenderThrottled for a sender over the address's limit, AutomaticMail for mail a machine sent, or a cause another feature adds."].Value;
        AddField(nameof(EmailQuarantineItem.Source), S["Source"], DataFieldType.Text, row => row.Source, email);
        AddField(nameof(EmailQuarantineItem.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), email).Description = S["Held, Released or Dismissed."].Value;
        AddField(nameof(EmailQuarantineItem.QuarantinedUtc), S["Quarantined"], DataFieldType.DateTime, row => row.QuarantinedUtc, email);
        AddField(nameof(EmailQuarantineItem.DecidedUtc), S["Released or dismissed"], DataFieldType.DateTime, row => row.DecidedUtc, email);
        AddField(nameof(EmailQuarantineItem.DecidedBy), S["Released or dismissed by"], DataFieldType.Text, row => row.DecidedBy, email);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<EmailQuarantineIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<EmailQuarantineIndex, string>>>(StringComparer.Ordinal)
        {
            [QuarantineItemIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<EmailQuarantineIndex> columns)
    {
        columns.Text(nameof(EmailQuarantineItem.AddressId), nameof(EmailQuarantineIndex.AddressId));
        columns.Text(nameof(EmailQuarantineItem.Sender), nameof(EmailQuarantineIndex.Sender));
        columns.Text(nameof(EmailQuarantineItem.Cause), nameof(EmailQuarantineIndex.Cause));
    }
}
