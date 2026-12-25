using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Boards.Core.Indexes;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Teams.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Boards.Reports;

/// <summary>
/// A data set of the Boards data source.
/// </summary>
public interface IBoardsDataSet : IRecordDataSet
{
}

/// <summary>
/// The Boards data source: the boards, their source, columns and who they are shared with, for reports and data
/// pipelines.
/// </summary>
public sealed class BoardsDataSource : RecordDataSource, IDataSource
{
    private readonly IBoardsDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardsDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public BoardsDataSource(IEnumerable<IBoardsDataSet> dataSets)
    {
        _dataSets = [.. dataSets];
    }

    /// <summary>
    /// Gets the data source's technical name.
    /// </summary>
    public static string Name => "Boards";

    /// <summary>
    /// Gets the data source's name.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<BoardsDataSource>("Boards");

    /// <summary>
    /// Gets the data source's description.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<BoardsDataSource>("Boards of cards in columns: their source, columns, limits and who they are shared with.");

    /// <inheritdoc />
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per board the reader may open: shared with everybody, with one of their teams, or their own.
/// </summary>
public sealed class BoardsDataSet : IndexedReportDataSet<Board, BoardIndex>, IBoardsDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "Boards";

    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardsDataSet"/> class.
    /// </summary>
    public BoardsDataSet(ISession session, IAuthorizationService authorizationService, IServiceProvider services, IStringLocalizer<BoardsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Boards"], stringLocalizer["One row per board you may open: its source, columns, limits and who it is shared with."]),
            session,
            authorizationService,
            BoardsConstants.CollectionName,
            BoardsPermissions.ManageOwnBoards)
    {
        _services = services;

        var S = stringLocalizer;
        var group = S["Board"].Value;
        var dates = S["Dates"].Value;

        AddField("ItemId", S["ID"], DataFieldType.Text, board => board.ItemId, group).Identifier();
        AddField("Name", S["Name"], DataFieldType.Text, board => board.Name, group);
        AddField("Description", S["Description"], DataFieldType.Text, board => board.Description, group);
        AddField("Source", S["Source"], DataFieldType.Text, board => board.Source, group).Description = S["The kind of records the board shows, such as Ticket."].Value;
        AddField("Sharing", S["Shared with"], DataFieldType.Text, board => board.Sharing.ToString(), group).Description = S["Personal, Team or Everybody."].Value;
        AddField("OwnerId", S["Owner ID"], DataFieldType.Text, board => board.OwnerId, group);
        AddField("SharedWithTeamId", S["Team ID"], DataFieldType.Text, board => board.SharedWithTeamId, group);
        AddField("Columns", S["Columns"], DataFieldType.Text, board => string.Join(", ", board.Columns.Select(column => column.Name)), group);
        AddField("ColumnCount", S["Number of columns"], DataFieldType.Integer, board => board.Columns.Count, group);
        AddField("LimitedColumns", S["Columns with a limit"], DataFieldType.Integer, board => board.Columns.Count(column => column.Limit is > 0), group);
        AddField("SwimlaneField", S["Swimlanes by"], DataFieldType.Text, board => board.SwimlaneField, group);
        AddField("Order", S["Position"], DataFieldType.Integer, board => board.Order, group);
        AddField("CreatedUtc", S["Created"], DataFieldType.DateTime, board => board.CreatedUtc, dates);
        AddField("ModifiedUtc", S["Changed"], DataFieldType.DateTime, board => board.ModifiedUtc ?? board.CreatedUtc, dates).Description = S["When the board last changed: what a pipeline reads new rows by."].Value;

        CompleteDescription();
    }

    /// <inheritdoc />
    protected override (string Field, Expression<Func<BoardIndex, DateTime>> Column)? DateColumn
        => ("ModifiedUtc", index => index.ModifiedUtc);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, Expression<Func<BoardIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<BoardIndex, string>>>(StringComparer.Ordinal)
        {
            ["ItemId"] = index => index.ItemId,
            ["OwnerId"] = index => index.OwnerId,
            ["SharedWithTeamId"] = index => index.SharedWithTeamId,
        };

    /// <inheritdoc />
    protected override void DescribeColumns(ReportIndexConditions<BoardIndex> columns)
        => columns.Text("Source", nameof(BoardIndex.Source));

    /// <inheritdoc />
    protected override async Task<Func<IQueryIndex<BoardIndex>, IQueryIndex<BoardIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        // The same boards the reader may open: shared with everybody, with one of their teams, or their own.
        var userId = context?.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var teams = string.IsNullOrEmpty(userId) || _services.GetService<ITeamMembershipService>() is not { } memberships
            ? []
            : (await memberships.GetMembershipsAsync(userId, cancellationToken: cancellationToken)).Select(member => member.TeamId).Distinct(StringComparer.Ordinal).ToArray();

        if (teams.Length == 0)
        {
            return rows => rows.Where(index => (index.OwnerId == null && index.SharedWithTeamId == null) || index.OwnerId == userId);
        }

        return rows => rows.Where(index =>
            (index.OwnerId == null && index.SharedWithTeamId == null)
            || index.OwnerId == userId
            || (index.SharedWithTeamId != null && index.SharedWithTeamId.IsIn(teams)));
    }
}
