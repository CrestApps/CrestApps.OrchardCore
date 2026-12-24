using System.Globalization;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Operations;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;

// Runs of reports that wait to be run, take filter choices from another data set, keep a calendar period or let the
// viewer exclude values. The runner's clock reads 20 March 2026.
public sealed class ReportDesignRunnerViewerTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public ReportDesignRunnerViewerTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
    }

    [Fact]
    public async Task RunAsync_FiltersOnly_ListsTheFiltersAndTheirChoicesWithoutADocument()
    {
        // Arrange
        var design = Customers();
        design.Query.Filters = [Region(), Placed("30")];
        design.Query.DataSets.Add(new ReportDataSetReference { Alias = "o", Source = "Memory", DataSet = "Order" });
        design.Query.Joins =
        [
            new ReportJoinDefinition
            {
                Alias = "o",
                Type = DataJoinType.Left,
                Conditions = [new ReportJoinCondition { LeftField = "c.Id", RightField = "o.CustomerId" }],
            },
        ];

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, null, null, new ReportRunOptions { FiltersOnly = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(run.Errors);
        Assert.True(run.AwaitingRun);
        Assert.Null(run.Document);
        Assert.Equal(["region", "placed"], run.Filters.Select(filter => filter.Definition.Id));
        Assert.Equal(["East", "North", "West"], run.Filters[0].Options.Select(option => option.Value));
    }

    [Fact]
    public async Task RunAsync_ChoicesFromAnotherDataSet_ListTheValueAndTextOfItsRows()
    {
        // Arrange
        var design = Orders();
        design.Query.Filters =
        [
            new ReportFilterDefinition
            {
                Id = "customer",
                Field = "o.CustomerId",
                Operator = DataFilterOperator.In,
                Exposed = true,
                Control = ReportFilterControl.MultiSelect,
                OptionSource = new ReportFilterOptionSource
                {
                    Kind = ReportFilterOptionKind.DataSet,
                    Source = "Memory",
                    DataSet = "Customer",
                    ValueField = "Id",
                    TextField = "Name",
                },
            },
        ];
        var values = new Dictionary<string, IList<string>> { ["customer"] = ["c1"] };

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, values, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(run.Errors);
        Assert.Equal(
            [("c1", "Acme"), ("c2", "Globex"), ("c3", "Initech"), ("c4", "Umbrella")],
            Assert.Single(run.Filters).Options.Select(option => (option.Value, option.Text)));
        Assert.Equal(["o1", "o2"], run.Document.Sections[0].Rows.Select(row => row.Cells[0]));
    }

    [Fact]
    public async Task RunAsync_ChoicesFromADataSetThatIsMissing_IsAWarning()
    {
        // Arrange
        var design = Orders();
        design.Query.Filters =
        [
            new ReportFilterDefinition
            {
                Id = "customer",
                Field = "o.CustomerId",
                Operator = DataFilterOperator.In,
                Exposed = true,
                Control = ReportFilterControl.MultiSelect,
                OptionSource = new ReportFilterOptionSource { Kind = ReportFilterOptionKind.DataSet, Source = "Memory", DataSet = "Nope", ValueField = "Id" },
            },
        ];

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(run.Errors);
        Assert.Empty(Assert.Single(run.Filters).Options);
        Assert.Contains(run.Warnings, warning => warning.Contains("Nope", StringComparison.Ordinal));
        Assert.Equal(5, run.RowCount);
    }

    [Fact]
    public async Task RunAsync_RecentPeriodToken_KeepsTheWholePeriodAndShowsTheToken()
    {
        // Arrange
        var design = Orders();
        design.Query.Filters = [Placed("previous:month")];

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(run.Errors);
        Assert.Equal(["o2", "o3"], run.Document.Sections[0].Rows.Select(row => row.Cells[0]));

        var filter = Assert.Single(run.Filters);
        Assert.Equal(ReportFilterControl.RelativeDate, filter.Control);
        Assert.Equal(["previous:month"], filter.Values);
    }

    [Fact]
    public async Task RunAsync_RecentPeriodPickedByTheViewer_ReplacesTheDefault()
    {
        // Arrange
        var design = Orders();
        design.Query.Filters = [Placed("previous:month")];
        var values = new Dictionary<string, IList<string>> { ["placed"] = ["todate:month"] };

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, values, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["o4", "o5"], run.Document.Sections[0].Rows.Select(row => row.Cells[0]));
        Assert.Equal(["todate:month"], Assert.Single(run.Filters).Values);
    }

    [Fact]
    public async Task RunAsync_RecentPeriodSharedByTwoQueries_KeepsThePeriodInBoth()
    {
        // Arrange
        var design = Orders();
        design.Query.Filters = [Placed("previous:month")];
        design.Queries =
        [
            new ReportNamedQuery
            {
                Id = "second",
                Name = "Second",
                Query = new ReportQueryDefinition
                {
                    DataSets = [new ReportDataSetReference { Alias = "o", Source = "Memory", DataSet = "Order" }],
                    Columns = [new ReportColumnDefinition { Id = "id", Field = "o.Id" }],
                    Sorts = [new ReportSortDefinition { ColumnId = "id" }],
                    Filters = [Placed("previous:month")],
                },
            },
        ];
        design.Visuals.Add(new ReportVisualDefinition { Id = "second", Type = ReportVisualType.Table, QueryId = "second" });

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(run.Errors);
        Assert.Empty(run.Warnings);
        Assert.All(run.Document.Sections, section => Assert.Equal(["o2", "o3"], section.Rows.Select(row => row.Cells[0])));
        Assert.Equal(["previous:month"], Assert.Single(run.Filters).Values);
    }

    [Fact]
    public async Task RunAsync_FilterTheViewerExcluded_KeepsTheRowsWithoutTheValuesPicked()
    {
        // Arrange
        var design = Customers();
        var region = Region();
        region.AllowExclude = true;
        design.Query.Filters = [region];
        var values = new Dictionary<string, IList<string>> { ["region"] = ["West"] };
        var options = new ReportRunOptions { ExcludedFilterIds = new HashSet<string>(StringComparer.Ordinal) { "region" } };

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, values, null, options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["c2", "c4"], run.Document.Sections[0].Rows.Select(row => row.Cells[0]));

        var filter = Assert.Single(run.Filters);
        Assert.True(filter.Excluded);
        Assert.Equal(DataFilterOperator.In, filter.Definition.Operator);
    }

    [Fact]
    public async Task RunAsync_ExcludeOnAFilterThatDoesNotAllowIt_IsIgnored()
    {
        // Arrange
        var design = Customers();
        design.Query.Filters = [Region()];
        var values = new Dictionary<string, IList<string>> { ["region"] = ["West"] };
        var options = new ReportRunOptions { ExcludedFilterIds = new HashSet<string>(StringComparer.Ordinal) { "region" } };

        // Act
        var run = await ReportDesignRunnerTests.Runner().RunAsync(design, values, null, options, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["c1", "c3"], run.Document.Sections[0].Rows.Select(row => row.Cells[0]));
        Assert.False(Assert.Single(run.Filters).Excluded);
    }

    private static ReportDesign Customers()
    {
        return new ReportDesign
        {
            ItemId = "customers",
            DisplayText = "Customers",
            OwnerId = "owner",
            Query = new ReportQueryDefinition
            {
                DataSets = [new ReportDataSetReference { Alias = "c", Source = "Memory", DataSet = "Customer" }],
                Columns = [new ReportColumnDefinition { Id = "id", Field = "c.Id" }],
                Sorts = [new ReportSortDefinition { ColumnId = "id" }],
            },
            Visuals = [new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table }],
        };
    }

    private static ReportDesign Orders()
    {
        return new ReportDesign
        {
            ItemId = "orders",
            DisplayText = "Orders",
            OwnerId = "owner",
            Query = new ReportQueryDefinition
            {
                DataSets = [new ReportDataSetReference { Alias = "o", Source = "Memory", DataSet = "Order" }],
                Columns = [new ReportColumnDefinition { Id = "id", Field = "o.Id" }],
                Sorts = [new ReportSortDefinition { ColumnId = "id" }],
            },
            Visuals = [new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table }],
        };
    }

    private static ReportFilterDefinition Region()
    {
        return new ReportFilterDefinition
        {
            Id = "region",
            Field = "c.Region",
            Operator = DataFilterOperator.In,
            Exposed = true,
            Control = ReportFilterControl.MultiSelect,
        };
    }

    private static ReportFilterDefinition Placed(string period)
    {
        return new ReportFilterDefinition
        {
            Id = "placed",
            Field = "o.PlacedUtc",
            Operator = DataFilterOperator.InLastDays,
            Values = [period],
            Exposed = true,
            Control = ReportFilterControl.RelativeDate,
        };
    }
}
