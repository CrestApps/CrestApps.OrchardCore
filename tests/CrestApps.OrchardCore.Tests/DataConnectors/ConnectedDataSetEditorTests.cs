using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// Pins the checks and the mapping the data set editor moved into <see cref="ConnectedDataSetEditor"/>: each problem on its
/// field, the technical name set only for a new data set, and the fields, schedule and refresh time it applies.
/// </summary>
public sealed class ConnectedDataSetEditorTests
{
    private const DataConnectorCapabilities AllReads = DataConnectorCapabilities.Live | DataConnectorCapabilities.Import | DataConnectorCapabilities.IncrementalImport;

    /// <summary>
    /// A blank name and a technical name that can't be used are reported on their own fields, and the bad name is
    /// still applied, as the editor did.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_MissingNameAndBadTechnicalName_ReportsEachOnItsField()
    {
        // Arrange
        var (editor, _) = Create();
        var dataSet = new ConnectedDataSet { ItemId = "new" };
        var errors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyAsync(dataSet, new ConnectedDataSetFieldsViewModel { DisplayText = " ", Name = "9lives", AccessMode = DataSetAccessMode.Live }, Descriptor(AllReads), isNew: true, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Equal(
        [
            (nameof(ConnectedDataSetFieldsViewModel.DisplayText), "The name is required."),
            (nameof(ConnectedDataSetFieldsViewModel.Name), "The technical name must start with a letter and hold only letters, digits and underscores."),
        ], errors);
        Assert.Equal("9lives", dataSet.Name);
    }

    /// <summary>
    /// A new data set takes its technical name from its name when none is entered; another data set's technical name is
    /// refused.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_NewDataSet_DerivesTheTechnicalNameAndRefusesATakenOne()
    {
        // Arrange
        var (editor, dataSets) = Create();
        dataSets.Add(new ConnectedDataSet { ItemId = "other", Name = "Taken" });
        var derived = new ConnectedDataSet { ItemId = "new1" };
        var taken = new ConnectedDataSet { ItemId = "new2" };
        var derivedErrors = new List<(string Key, string Message)>();
        var takenErrors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyAsync(derived, new ConnectedDataSetFieldsViewModel { DisplayText = "Sales orders", AccessMode = DataSetAccessMode.Live }, Descriptor(AllReads), isNew: true, (key, message) => derivedErrors.Add((key, message)));
        await editor.ApplyAsync(taken, new ConnectedDataSetFieldsViewModel { DisplayText = "Again", Name = " Taken ", AccessMode = DataSetAccessMode.Live }, Descriptor(AllReads), isNew: true, (key, message) => takenErrors.Add((key, message)));

        // Assert
        Assert.Empty(derivedErrors);
        Assert.Equal("Sales_orders", derived.Name);
        Assert.Equal([(nameof(ConnectedDataSetFieldsViewModel.Name), "Another data set already has the technical name 'Taken'.")], takenErrors);
    }

    /// <summary>
    /// An existing data set keeps its technical name, whatever is posted, because consumers and the read permission are
    /// keyed by it.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ExistingDataSet_KeepsItsTechnicalName()
    {
        // Arrange
        var (editor, _) = Create();
        var dataSet = DataConnectorTestData.DataSet(DataSetAccessMode.Live);
        var errors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyAsync(dataSet, new ConnectedDataSetFieldsViewModel { DisplayText = "Renamed", Name = "Changed", AccessMode = DataSetAccessMode.Live }, Descriptor(AllReads), isNew: false, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Items", dataSet.Name);
        Assert.Equal("Renamed", dataSet.DisplayText);
    }

    /// <summary>
    /// An access mode the connector does not offer, or no enabled connector, is reported on the access mode.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_UnsupportedAccessMode_IsReported()
    {
        // Arrange
        var (editor, _) = Create();
        var liveErrors = new List<(string Key, string Message)>();
        var importErrors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyAsync(DataConnectorTestData.DataSet(), new ConnectedDataSetFieldsViewModel { DisplayText = "Items", AccessMode = DataSetAccessMode.Live }, Descriptor(DataConnectorCapabilities.Import), isNew: false, (key, message) => liveErrors.Add((key, message)));
        await editor.ApplyAsync(DataConnectorTestData.DataSet(), new ConnectedDataSetFieldsViewModel { DisplayText = "Items", AccessMode = DataSetAccessMode.Imported }, null, isNew: false, (key, message) => importErrors.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(ConnectedDataSetFieldsViewModel.AccessMode), "This connector can't read data sets live; import it instead.")], liveErrors);
        Assert.Contains((nameof(ConnectedDataSetFieldsViewModel.AccessMode), "This connector can't import data sets; read it live instead."), importErrors);
    }

    /// <summary>
    /// Fields without a source are dropped; a field name that can't be used and a repeated one are reported on the
    /// fields; the others are trimmed and named after their source when no name is entered.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_Fields_AreCheckedAndMapped()
    {
        // Arrange
        var (editor, _) = Create();
        var dataSet = DataConnectorTestData.DataSet(DataSetAccessMode.Live);
        var errors = new List<(string Key, string Message)>();
        var model = new ConnectedDataSetFieldsViewModel
        {
            DisplayText = "Items",
            AccessMode = DataSetAccessMode.Live,
            DefaultDateField = "Modified",
            Fields =
            [
                new() { SourceName = "address.city", DisplayName = " City ", Type = DataFieldType.Text, IsIncluded = true },
                new() { SourceName = " " },
                new() { SourceName = "id", Name = "1st", Type = DataFieldType.Integer, IsIncluded = true },
                new() { SourceName = "other", Name = "ADDRESS_CITY", Type = DataFieldType.Text, IsIncluded = true },
                new() { SourceName = "modified", Name = " Modified ", Type = DataFieldType.DateTime, IsIncluded = true },
            ],
        };

        // Act
        await editor.ApplyAsync(dataSet, model, Descriptor(AllReads), isNew: false, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Equal(
        [
            (nameof(ConnectedDataSetFieldsViewModel.Fields), "The field name '1st' must start with a letter and hold only letters, digits and underscores."),
            (nameof(ConnectedDataSetFieldsViewModel.Fields), "Two fields are named 'ADDRESS_CITY'."),
        ], errors);
        Assert.Equal(["address_city", "1st", "ADDRESS_CITY", "Modified"], dataSet.Fields.Select(field => field.Name));
        Assert.Equal("City", dataSet.Fields[0].DisplayName);
        Assert.Equal("Modified", dataSet.Fields[3].DisplayName);
        Assert.Equal("Modified", dataSet.DefaultDateField);
    }

    /// <summary>
    /// An imported data set needs a refresh interval between a minute and a year, and an incremental refresh needs a
    /// connector that can do it, an identifier and a growing field, each reported on its own field.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ImportedRefresh_IsChecked()
    {
        // Arrange
        var (editor, _) = Create();
        var intervalErrors = new List<(string Key, string Message)>();
        var connectorErrors = new List<(string Key, string Message)>();
        var identifierErrors = new List<(string Key, string Message)>();
        var fieldErrors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyAsync(DataConnectorTestData.DataSet(), Imported(0, DataSetRefreshMode.Full, null, identifier: true), Descriptor(AllReads), false, (key, message) => intervalErrors.Add((key, message)));
        await editor.ApplyAsync(DataConnectorTestData.DataSet(), Imported(60, DataSetRefreshMode.Incremental, "Modified", identifier: true), Descriptor(DataConnectorCapabilities.Import), false, (key, message) => connectorErrors.Add((key, message)));
        await editor.ApplyAsync(DataConnectorTestData.DataSet(), Imported(60, DataSetRefreshMode.Incremental, "Modified", identifier: false), Descriptor(AllReads), false, (key, message) => identifierErrors.Add((key, message)));
        await editor.ApplyAsync(DataConnectorTestData.DataSet(), Imported(60, DataSetRefreshMode.Incremental, "Name", identifier: true), Descriptor(AllReads), false, (key, message) => fieldErrors.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(ConnectedDataSetFieldsViewModel.RefreshIntervalMinutes), "The refresh interval must be between 1 minute and one year, or empty to refresh only on demand.")], intervalErrors);
        Assert.Equal([(nameof(ConnectedDataSetFieldsViewModel.RefreshMode), "This connector can't refresh incrementally.")], connectorErrors);
        Assert.Equal([(nameof(ConnectedDataSetFieldsViewModel.RefreshMode), "An incremental refresh needs at least one identifier field, to replace the rows that changed.")], identifierErrors);
        Assert.Equal([(nameof(ConnectedDataSetFieldsViewModel.IncrementalField), "An incremental refresh needs a date or number field that grows when a row changes.")], fieldErrors);
    }

    /// <summary>
    /// A valid data set gets the entered values, trimmed, and its next refresh is due an interval after the last one, or
    /// now when it never ran; without an interval it has none.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_ValidDataSet_SavesTheValuesAndTheNextRefresh()
    {
        // Arrange
        var (editor, _) = Create();
        var refreshed = DataConnectorTestData.DataSet();
        refreshed.Import = new DataSetImportState { LastRefreshUtc = new DateTime(2026, 10, 30, 8, 0, 0, DateTimeKind.Utc) };
        var neverRefreshed = DataConnectorTestData.DataSet();
        var onDemand = DataConnectorTestData.DataSet();
        onDemand.Import = new DataSetImportState { NextRefreshUtc = DateTime.UtcNow };
        var errors = new List<(string Key, string Message)>();
        var model = Imported(90, DataSetRefreshMode.Incremental, "Modified", identifier: true);
        model.Description = "  Orders  ";
        model.Resource = " orders ";
        model.IsEnabled = true;
        model.SchemaChangePolicy = DataSetSchemaChangePolicy.Fail;

        // Act
        await editor.ApplyAsync(refreshed, model, Descriptor(AllReads), false, (key, message) => errors.Add((key, message)));
        await editor.ApplyAsync(neverRefreshed, Imported(90, DataSetRefreshMode.Full, null, identifier: true), Descriptor(AllReads), false, (key, message) => errors.Add((key, message)));
        await editor.ApplyAsync(onDemand, Imported(null, DataSetRefreshMode.Full, " ", identifier: true), Descriptor(AllReads), false, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Items", refreshed.DisplayText);
        Assert.Equal("Orders", refreshed.Description);
        Assert.Equal("orders", refreshed.Resource);
        Assert.True(refreshed.IsEnabled);
        Assert.Equal(DataSetRefreshMode.Incremental, refreshed.Refresh.Mode);
        Assert.Equal("Modified", refreshed.Refresh.IncrementalField);
        Assert.Equal(90, refreshed.Refresh.IntervalMinutes);
        Assert.Equal(DataSetSchemaChangePolicy.Fail, refreshed.Refresh.SchemaChangePolicy);
        Assert.Equal(new DateTime(2026, 10, 30, 9, 30, 0, DateTimeKind.Utc), refreshed.Import.NextRefreshUtc);
        Assert.Equal(new FixedClock().UtcNow, neverRefreshed.Import.NextRefreshUtc);
        Assert.Null(onDemand.Import.NextRefreshUtc);
        Assert.Null(onDemand.Refresh.IncrementalField);
    }

    private static ConnectedDataSetFieldsViewModel Imported(int? interval, DataSetRefreshMode mode, string incrementalField, bool identifier)
        => new()
        {
            DisplayText = " Items ",
            AccessMode = DataSetAccessMode.Imported,
            RefreshIntervalMinutes = interval,
            RefreshMode = mode,
            IncrementalField = incrementalField,
            Fields =
            [
                new() { SourceName = "id", Name = "Id", Type = DataFieldType.Integer, IsIdentifier = identifier, IsIncluded = true },
                new() { SourceName = "name", Name = "Name", Type = DataFieldType.Text, IsIncluded = true },
                new() { SourceName = "modified", Name = "Modified", Type = DataFieldType.DateTime, IsIncluded = true },
            ],
        };

    private static DataConnectorDescriptor Descriptor(DataConnectorCapabilities capabilities)
        => new FakeDataConnectorManager().Add("Test", capabilities).GetDescriptor("Test");

    private static (ConnectedDataSetEditor Editor, FakeConnectedDataSetStore DataSets) Create()
    {
        var dataSets = new FakeConnectedDataSetStore();

        return (new ConnectedDataSetEditor(dataSets, new FixedClock(), new PassThroughStringLocalizer<ConnectedDataSetEditor>()), dataSets);
    }
}
