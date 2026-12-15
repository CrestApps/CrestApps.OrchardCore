using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using Moq;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// Pins the deletes and the refresh request the connections and data sets pages moved into
/// <see cref="DataConnectorCommands"/>: a connection a data set reads is kept, and a data set goes with its rows and
/// refreshes, and nothing else.
/// </summary>
public sealed class DataConnectorCommandsTests
{
    /// <summary>
    /// A connection that a data set still reads is not deleted, and the data sets that read it are returned for the
    /// page's message.
    /// </summary>
    [Fact]
    public async Task DeleteConnectionAsync_ReadByADataSet_KeepsTheConnection()
    {
        // Arrange
        var (commands, connections, dataSets, _, _) = Create();
        var connection = DataConnectorTestData.Connection();
        connections.Add(connection);
        dataSets.Add(DataConnectorTestData.DataSet());

        // Act
        var readers = await commands.DeleteConnectionAsync(connection, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["dataset1"], readers.Select(dataSet => dataSet.ItemId));
        Assert.Empty(connections.Deleted);
        Assert.True(connections.Items.ContainsKey("connection1"));
    }

    /// <summary>
    /// A connection no data set reads is deleted, and only that connection.
    /// </summary>
    [Fact]
    public async Task DeleteConnectionAsync_NotRead_DeletesOnlyThatConnection()
    {
        // Arrange
        var (commands, connections, dataSets, _, _) = Create();
        var connection = DataConnectorTestData.Connection();
        connections.Add(connection);
        connections.Add(new DataConnection { ItemId = "connection2", Name = "Other", DisplayText = "Other", Connector = "Test" });
        var otherDataSet = DataConnectorTestData.DataSet();
        otherDataSet.ConnectionId = "connection2";
        dataSets.Add(otherDataSet);

        // Act
        var readers = await commands.DeleteConnectionAsync(connection, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(readers);
        Assert.Equal(["connection1"], connections.Deleted);
        Assert.Equal(["connection2"], connections.Items.Keys);
        Assert.Empty(dataSets.Deleted);
    }

    /// <summary>
    /// Deleting a data set removes all its imported rows, then all its refreshes, then the data set itself, and leaves
    /// the other data sets and the connection alone.
    /// </summary>
    [Fact]
    public async Task DeleteDataSetAsync_RemovesRowsThenRefreshesThenTheDataSet()
    {
        // Arrange
        var (commands, connections, dataSets, runs, rows) = Create();
        var steps = new List<string>();
        rows
            .Setup(store => store.DeleteAllAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyCollection<string>, CancellationToken>((dataSetId, keep, _) =>
                steps.Add($"rows:{dataSetId}:keep={keep?.Count ?? -1}:pruned={runs.Pruned.Count}:stored={dataSets.Items.ContainsKey(dataSetId)}"))
            .Returns(Task.CompletedTask);
        connections.Add(DataConnectorTestData.Connection());
        var dataSet = DataConnectorTestData.DataSet();
        dataSets.Add(dataSet);
        dataSets.Add(new ConnectedDataSet { ItemId = "dataset2", Name = "Other", ConnectionId = "connection1" });

        // Act
        await commands.DeleteDataSetAsync(dataSet, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["rows:dataset1:keep=-1:pruned=0:stored=True"], steps);
        Assert.Equal([("dataset1", 0)], runs.Pruned);
        Assert.Equal(["dataset1"], dataSets.Deleted);
        Assert.Equal(["dataset2"], dataSets.Items.Keys);
        Assert.Empty(connections.Deleted);
    }

    /// <summary>
    /// Asking for a refresh records the time on the data set and saves it, keeping what the last refreshes left.
    /// </summary>
    [Fact]
    public async Task RequestRefreshAsync_RecordsTheRequestAndSaves()
    {
        // Arrange
        var (commands, _, dataSets, _, _) = Create();
        var dataSet = DataConnectorTestData.DataSet();
        dataSet.Import = new DataSetImportState { RowCount = 42 };
        dataSets.Add(dataSet);
        var fresh = DataConnectorTestData.DataSet(name: "Fresh");
        fresh.ItemId = "dataset2";
        fresh.Import = null;
        dataSets.Add(fresh);

        // Act
        await commands.RequestRefreshAsync(dataSet, TestContext.Current.CancellationToken);
        await commands.RequestRefreshAsync(fresh, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new FixedClock().UtcNow, dataSet.Import.RefreshRequestedUtc);
        Assert.Equal(42, dataSet.Import.RowCount);
        Assert.Equal(new FixedClock().UtcNow, fresh.Import.RefreshRequestedUtc);
        Assert.Equal(["dataset1", "dataset2"], dataSets.Updated);
    }

    private static (DataConnectorCommands Commands, FakeDataConnectionStore Connections, FakeConnectedDataSetStore DataSets, FakeRefreshRunStore Runs, Mock<IDataSetRowStore> Rows) Create()
    {
        var connections = new FakeDataConnectionStore();
        var dataSets = new FakeConnectedDataSetStore();
        var runs = new FakeRefreshRunStore();
        var rows = new Mock<IDataSetRowStore>();

        return (new DataConnectorCommands(connections, dataSets, runs, rows.Object, new FixedClock()), connections, dataSets, runs, rows);
    }
}
