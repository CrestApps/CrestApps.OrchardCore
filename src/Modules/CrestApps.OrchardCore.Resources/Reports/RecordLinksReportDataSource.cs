using System.Linq.Expressions;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Resources.Reports;

/// <summary>
/// A data set of the Record links data source.
/// </summary>
public interface IRecordLinksReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Record links data source: which records of any modules are linked, and how, for reports and data pipelines.
/// </summary>
public sealed class RecordLinksReportDataSource : RecordDataSource, IDataSource
{
    private readonly IRecordLinksReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinksReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public RecordLinksReportDataSource(IEnumerable<IRecordLinksReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the data source's technical name.
    /// </summary>
    public static string Name => "RecordLinks";

    /// <summary>
    /// Gets the data source's name.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<RecordLinksReportDataSource>("Record links");

    /// <summary>
    /// Gets the data source's description.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<RecordLinksReportDataSource>("The links between records of any modules: which two records, how they relate and when the link was made.");

    /// <inheritdoc />
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per record link. A link names records of every module, so only a reader with
/// <see cref="RecordLinkPermissions.ManageRecordLinks"/> reads the data set.
/// </summary>
public sealed class RecordLinksReportDataSet : IndexedReportDataSet<RecordLink, RecordLinkIndex>, IRecordLinksReportDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "RecordLinks";

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinksReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinksReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<RecordLinksReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Record links"], stringLocalizer["One row per link between two records: the record it was made on, the record it links to and how they relate."]),
            session,
            authorizationService,
            RecordLinkConstants.CollectionName,
            RecordLinkPermissions.ManageRecordLinks)
    {
        var S = stringLocalizer;
        var group = S["Link"].Value;

        AddField("ItemId", S["ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField("FromKind", S["From kind"], DataFieldType.Text, record => record.From.Kind, group).Description = S["The kind of record the link was made on, such as Ticket."].Value;
        AddField("FromId", S["From ID"], DataFieldType.Text, record => record.From.Id, group).Identifier();
        AddField("ToKind", S["To kind"], DataFieldType.Text, record => record.To.Kind, group).Description = S["The kind of record it links to, such as Asset."].Value;
        AddField("ToId", S["To ID"], DataFieldType.Text, record => record.To.Id, group).Identifier();
        AddField("Kind", S["Link kind"], DataFieldType.Text, record => record.Kind, group).Description = S["How the first record relates to the second, such as Related or Problem."].Value;
        AddField("CreatedById", S["Made by"], DataFieldType.Text, record => record.CreatedById, group).Identifier();
        AddField("CreatedUtc", S["Made"], DataFieldType.DateTime, record => record.CreatedUtc, group);

        CompleteDescription();
    }

    /// <inheritdoc />
    protected override (string Field, Expression<Func<RecordLinkIndex, DateTime>> Column)? DateColumn
        => ("CreatedUtc", index => index.CreatedUtc);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, Expression<Func<RecordLinkIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<RecordLinkIndex, string>>>(StringComparer.Ordinal)
        {
            ["ItemId"] = index => index.ItemId,
            ["FromId"] = index => index.FromId,
            ["ToId"] = index => index.ToId,
        };

    /// <inheritdoc />
    protected override void DescribeColumns(ReportIndexConditions<RecordLinkIndex> columns)
    {
        columns.Text("Kind", nameof(RecordLinkIndex.Kind));
        columns.Text("FromKind", nameof(RecordLinkIndex.FromKind));
        columns.Text("ToKind", nameof(RecordLinkIndex.ToKind));
    }
}
