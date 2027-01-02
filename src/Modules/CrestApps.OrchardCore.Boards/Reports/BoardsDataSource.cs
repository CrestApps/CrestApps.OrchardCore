using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Boards.Reports;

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
