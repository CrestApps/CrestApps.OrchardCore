using System.Linq.Expressions;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Changes.Reports;

/// <summary>
/// A data set of the Changes data source.
/// </summary>
public interface IChangesReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Changes data source, for reports and data pipelines: the changes, their type, risk, state, window and approval.
/// A person reads the changes of the desks whose every ticket they may view.
/// </summary>
public sealed class ChangesReportDataSource : RecordDataSource, IDataSource
{
    private readonly IChangesReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangesReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ChangesReportDataSource(IEnumerable<IChangesReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Changes";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ChangesReportDataSource>("Changes");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ChangesReportDataSource>("The changes: their type, risk, state, planned and actual windows and approval, for change success, emergency ratio and CAB reports.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per change.
/// </summary>
public sealed class ChangesDataSet : IndexedReportDataSet<ContentItem, ChangeIndex>, IChangesReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "Changes";

    /// <summary>
    /// The ticket id field.
    /// </summary>
    public const string TicketIdField = "TicketId";

    private readonly ITicketAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangesDataSet"/> class.
    /// </summary>
    public ChangesDataSet(ISession session, IAuthorizationService authorizationService, ITicketAccessService access, IStringLocalizer<ChangesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Changes"], stringLocalizer["One row per change: its number, desk, type, risk, state, planned and actual windows, and approval outcome."]),
            session,
            authorizationService,
            null,
            TicketsChangesPermissions.ViewChanges)
    {
        _access = access;

        var S = stringLocalizer;
        var group = S["Change"].Value;
        var dates = S["Dates"].Value;

        AddField(TicketIdField, S["Ticket ID"], DataFieldType.Text, item => item.ContentItemId, group).Identifier();
        AddField("Number", S["Number"], DataFieldType.Text, item => item.GetOrCreate<TicketPart>().Number, group);
        AddField("Subject", S["Subject"], DataFieldType.Text, item => item.DisplayText, group);
        AddField("DeskId", S["Desk ID"], DataFieldType.Text, item => item.GetOrCreate<TicketPart>().DeskId, group);
        AddField("ChangeType", S["Type"], DataFieldType.Text, item => item.GetOrCreate<ChangePart>().Type.ToString(), group);
        AddField("Risk", S["Risk"], DataFieldType.Text, item => item.GetOrCreate<ChangePart>().Risk.ToString(), group);
        AddField("RiskScore", S["Risk score"], DataFieldType.Integer, item => item.GetOrCreate<ChangePart>().RiskScore, group);
        AddField("State", S["State"], DataFieldType.Text, item => item.GetOrCreate<ChangePart>().State.ToString(), group);
        AddField("ApprovalOutcome", S["Approval"], DataFieldType.Text, item => item.GetOrCreate<ChangePart>().ApprovalOutcome.ToString(), group);
        AddField("ReviewOutcome", S["Review"], DataFieldType.Text, item => item.GetOrCreate<ChangePart>().ReviewOutcome?.ToString(), group);
        AddField("PlannedStartUtc", S["Planned start"], DataFieldType.DateTime, item => item.GetOrCreate<ChangePart>().PlannedStartUtc, dates);
        AddField("PlannedEndUtc", S["Planned end"], DataFieldType.DateTime, item => item.GetOrCreate<ChangePart>().PlannedEndUtc, dates);
        AddField("ActualStartUtc", S["Actual start"], DataFieldType.DateTime, item => item.GetOrCreate<ChangePart>().ActualStartUtc, dates);
        AddField("ActualEndUtc", S["Actual end"], DataFieldType.DateTime, item => item.GetOrCreate<ChangePart>().ActualEndUtc, dates);
        AddField("SubmittedUtc", S["Submitted"], DataFieldType.DateTime, item => item.GetOrCreate<ChangePart>().SubmittedUtc, dates);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<ChangeIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ChangeIndex, string>>>(StringComparer.Ordinal)
        {
            [TicketIdField] = index => index.ContentItemId,
            ["DeskId"] = index => index.DeskId,
        };

    /// <inheritdoc/>
    protected override bool CanAggregate => false;

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<ChangeIndex> columns)
    {
        columns.Text("Number", nameof(ChangeIndex.Number));
        columns.Text("ChangeType", nameof(ChangeIndex.ChangeType));
        columns.Text("State", nameof(ChangeIndex.State));
        columns.Text("Risk", nameof(ChangeIndex.Risk));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<ChangeIndex>, IQueryIndex<ChangeIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        // The changes of the desks whose every ticket the person may view; templates are not changes.
        var desks = (await _access.GetViewScopesAsync(context?.User, cancellationToken))
            .Where(scope => scope.Value == TicketViewScope.All)
            .Select(scope => scope.Key)
            .ToArray();

        if (desks.Length == 0)
        {
            return null;
        }

        return rows => rows.Where(index => index.DeskId.IsIn(desks) && index.IsTemplate == false);
    }
}
