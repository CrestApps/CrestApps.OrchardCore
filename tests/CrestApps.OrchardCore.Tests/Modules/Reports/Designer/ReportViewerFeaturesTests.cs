using System.Globalization;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Models;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Operations;
using static CrestApps.OrchardCore.Tests.Modules.Reports.Designer.ReportDesignerTestServices;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Designer;

// Column links, viewer sorting and the choices of filters a report lists without running: the report features people
// who build reports in Tableau expect.
public sealed class ReportViewerFeaturesTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public ReportViewerFeaturesTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
    }

    [Fact]
    public async Task Build_LinkedColumn_LinksEachCellWithValuesOfItsRow()
    {
        // Arrange
        var query = CustomersOnly();
        query.Columns[1].Link = new ReportColumnLink { Url = "/Admin/customers/{id}?name={value}", OpenInNewTab = true };
        var visual = new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table, ColumnIds = ["name"] };

        // Act
        var document = DocumentBuilder().Build(null, [visual], await RunAsync(query, [visual], SalesData()));

        // Assert
        var cell = Assert.Single(document.Sections).Rows[0].Cells[0];
        Assert.True(ReportValue.TryGetLink(cell, out var text, out var url, out var openInNewTab));
        Assert.Equal("Acme", text);
        Assert.Equal("/Admin/customers/c1?name=Acme", url);
        Assert.True(openInNewTab);
    }

    [Fact]
    public async Task Build_LinkedColumn_EncodesValuesAndFillsTheText()
    {
        // Arrange
        var query = CustomersOnly();
        query.Columns[1].Link = new ReportColumnLink { Url = "https://example.com/search?q={value}&region={region}", Text = "{value} ({region})" };

        // Act
        var document = DocumentBuilder().Build(null, [], await RunAsync(query, [], SearchData()));

        // Assert
        Assert.True(ReportValue.TryGetLink(Assert.Single(document.Sections).Rows[0].Cells[1], out var text, out var url, out var openInNewTab));
        Assert.Equal("A&B Co (West)", text);
        Assert.Equal("https://example.com/search?q=A%26B%20Co&region=West", url);
        Assert.False(openInNewTab);
    }

    [Fact]
    public async Task Build_LinkToAnUnsafeAddress_LeavesTheCellAsText()
    {
        // Arrange
        var query = CustomersOnly();
        query.Columns[1].Link = new ReportColumnLink { Url = "javascript:alert('{value}')" };

        // Act
        var document = DocumentBuilder().Build(null, [], await RunAsync(query, [], SalesData()));

        // Assert
        var cell = Assert.Single(document.Sections).Rows[0].Cells[1];
        Assert.False(ReportValue.TryGetLink(cell, out _, out _));
        Assert.Equal("Acme", cell);
    }

    [Fact]
    public async Task Build_LinkWhoseAddressIsTheValue_UsesItWithoutEncoding()
    {
        // Arrange
        var query = CustomersOnly();
        query.Columns[1].Link = new ReportColumnLink { Url = "{path}" };
        query.Columns[0].Link = new ReportColumnLink { Url = "{region}" };
        query.Columns.Add(new ReportColumnDefinition { Id = "email", Field = "c.Email", Label = "Email", Link = new ReportColumnLink { Url = "mailto:{value}" } });
        query.Columns.Add(new ReportColumnDefinition { Id = "path", Field = "c.Path", Label = "Path", Hidden = true });

        // Act
        var document = DocumentBuilder().Build(null, [], await RunAsync(query, [], SearchData()));

        // Assert
        var row = Assert.Single(document.Sections).Rows[0];

        // A site path held in the data is the address itself.
        Assert.True(ReportValue.TryGetLink(row.Cells[1], out _, out var path));
        Assert.Equal("/customers/a&b", path);

        // An email address keeps its @ and +.
        Assert.True(ReportValue.TryGetLink(row.Cells[2], out _, out var mail));
        Assert.Equal("mailto:sales+us@a-b.example.com", mail);

        // "West" is neither a site path nor an absolute address, so the id stays plain text.
        Assert.False(ReportValue.TryGetLink(row.Cells[0], out _, out _));
    }

    [Fact]
    public async Task Build_LinkToADimensionTheTableDoesNotShow_KeepsItsValueInEachRow()
    {
        // Arrange: the table lists the customer and the revenue, and the customer links to its id, which it doesn't show.
        var query = RevenueByCustomer();
        query.Columns.Insert(1, new ReportColumnDefinition { Id = "customerId", Field = "c.Id", Label = "Customer id" });
        query.Columns[0].Link = new ReportColumnLink { Url = "/customers/{customerId}" };
        var visual = new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table, ColumnIds = ["customer", "revenue"] };

        // Act
        var document = DocumentBuilder().Build(null, [visual], await RunAsync(query, [visual], SalesData()));

        // Assert
        var section = Assert.Single(document.Sections);
        var urls = section.Rows.Select(row => ReportValue.TryGetLink(row.Cells[0], out _, out var url) ? url : null).ToList();
        Assert.Equal(["/customers/c1", "/customers/c2", "/customers/c3"], urls);
        Assert.Equal(["Customer", "Revenue"], section.Columns.Select(column => column.Label));
    }

    [Fact]
    public async Task Build_LinkNamingAValueTheRowDoesNotHave_LeavesTheCellAsText()
    {
        // Arrange
        var query = CustomersOnly();
        query.Columns[1].Link = new ReportColumnLink { Url = "/Admin/customers/{missing}/Edit" };

        // Act
        var document = DocumentBuilder().Build(null, [], await RunAsync(query, [], SalesData()));

        // Assert
        var cell = Assert.Single(document.Sections).Rows[0].Cells[1];
        Assert.False(ReportValue.TryGetLink(cell, out _, out _));
        Assert.Equal("Acme", cell);
    }

    [Fact]
    public async Task ExecuteAsync_RecentPeriodOnAFilterNoViewerChanges_KeepsTheWholePeriod()
    {
        // Arrange: a view or any other query the engine runs on its own, with no report runner around it.
        var query = Orders([new ReportFilterDefinition { Id = "placed", Field = "o.PlacedUtc", Operator = DataFilterOperator.InLastDays, Values = ["previous:month"] }]);

        // Act
        var result = await Engine(SalesData()).ExecuteAsync(query, Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["o2", "o3"], result.Rows.Select(row => row[0]));
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, "o4")]
    [InlineData(DayOfWeek.Sunday, "")]
    public async Task ExecuteAsync_ThisWeek_StartsOnTheFirstDayOfWeekOfTheRun(DayOfWeek firstDayOfWeek, string expected)
    {
        // Arrange: today is Sunday, March 15; the only order that week was placed on Saturday, March 14.
        var query = Orders([new ReportFilterDefinition { Id = "placed", Field = "o.PlacedUtc", Operator = DataFilterOperator.InLastDays, Values = ["this:week"] }]);
        var context = Context();
        context.FirstDayOfWeek = firstDayOfWeek;

        // Act
        var result = await Engine(SalesData()).ExecuteAsync(query, context, TestContext.Current.CancellationToken);

        // Assert
        var actual = string.Join(",", result.Rows.Select(row => (string)row[0]));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task Build_ViewerSortOnASortableTable_SortsTheRowsAndMarksTheHeader()
    {
        // Arrange
        var query = RevenueByCustomer();
        var visual = new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table, AllowSorting = true, ShowTotals = true };
        var sorts = new Dictionary<string, ReportSortDefinition> { ["table"] = new() { ColumnId = "revenue", Descending = true } };

        // Act
        var document = DocumentBuilder().Build(null, [visual], await RunAsync(query, [visual], SalesData()), sorts: sorts);

        // Assert
        var section = Assert.Single(document.Sections);
        Assert.Equal(["Globex", "Acme", "Initech"], section.Rows.Take(3).Select(row => row.Cells[0]));
        Assert.Equal(ReportRowKind.GrandTotal, section.Rows[^1].Kind);
        Assert.Equal(["customer", "revenue"], section.Columns.Select(column => column.SortKey));
        Assert.Equal([ReportColumnSort.None, ReportColumnSort.Descending], section.Columns.Select(column => column.Sort));
    }

    [Fact]
    public async Task Build_ViewerSortOnATableThatDoesNotAllowIt_KeepsTheReportOrder()
    {
        // Arrange
        var query = RevenueByCustomer();
        query.Sorts = [new ReportSortDefinition { ColumnId = "customer" }];
        var visual = new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table };
        var sorts = new Dictionary<string, ReportSortDefinition> { ["table"] = new() { ColumnId = "revenue", Descending = true } };

        // Act
        var document = DocumentBuilder().Build(null, [visual], await RunAsync(query, [visual], SalesData()), sorts: sorts);

        // Assert
        var section = Assert.Single(document.Sections);
        Assert.Equal(["Acme", "Globex", "Initech"], section.Rows.Select(row => row.Cells[0]));
        Assert.All(section.Columns, column => Assert.Null(column.SortKey));
    }

    [Fact]
    public async Task Build_ViewerSortAscending_SortsAfterTheTopRowsAreKept()
    {
        // Arrange
        var query = RevenueByCustomer();
        query.Sorts = [new ReportSortDefinition { ColumnId = "revenue", Descending = true }];
        query.Limit = 2;
        var visual = new ReportVisualDefinition { Id = "table", Type = ReportVisualType.Table, AllowSorting = true };
        var sorts = new Dictionary<string, ReportSortDefinition> { ["table"] = new() { ColumnId = "revenue" } };

        // Act
        var document = DocumentBuilder().Build(null, [visual], await RunAsync(query, [visual], SalesData()), sorts: sorts);

        // Assert
        var section = Assert.Single(document.Sections);
        Assert.Equal(["Acme", "Globex"], section.Rows.Select(row => row.Cells[0]));
        Assert.Equal(ReportColumnSort.Ascending, section.Columns[1].Sort);
    }

    [Fact]
    public async Task ListFilterOptionsAsync_ListsTheValuesInTheDataWithoutComputingTheResult()
    {
        // Arrange
        var query = CustomersOnly();
        query.Filters =
        [
            new ReportFilterDefinition { Id = "active", Field = "c.Active", Operator = DataFilterOperator.Equals, Values = ["true"] },
            new ReportFilterDefinition { Id = "region", Field = "c.Region", Operator = DataFilterOperator.In, Exposed = true, Control = ReportFilterControl.MultiSelect },
        ];
        var context = Context();
        var plan = await Planner(SalesData()).PlanAsync(query, context.DataSourceContext, TestContext.Current.CancellationToken);

        // Act
        var options = await Engine(SalesData()).ListFilterOptionsAsync(plan, context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["East", "North", "West"], options["region"].Select(option => option.Value));
    }

    [Fact]
    public async Task ExecuteAsync_FilterWithChoicesFromAList_DoesNotListTheValuesInTheData()
    {
        // Arrange
        var query = CustomersOnly();
        query.Filters =
        [
            new ReportFilterDefinition
            {
                Id = "region",
                Field = "c.Region",
                Operator = DataFilterOperator.In,
                Exposed = true,
                Control = ReportFilterControl.MultiSelect,
                OptionSource = new ReportFilterOptionSource
                {
                    Kind = ReportFilterOptionKind.List,
                    Items = [new ReportFilterListItem { Value = "West", Text = "The west" }],
                },
            },
        ];

        // Act
        var result = await Engine(SalesData()).ExecuteAsync(query, Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.FilterOptions.ContainsKey("region"));
        Assert.Equal(4, result.Rows.Count);
    }

    private static ReportQueryDefinition CustomersOnly()
    {
        return new ReportQueryDefinition
        {
            DataSets = [new ReportDataSetReference { Alias = "c", Source = "Memory", DataSet = "Customer" }],
            Columns =
            [
                new ReportColumnDefinition { Id = "id", Field = "c.Id", Label = "Id" },
                new ReportColumnDefinition { Id = "name", Field = "c.Name", Label = "Name" },
                new ReportColumnDefinition { Id = "region", Field = "c.Region", Label = "Region", Hidden = true },
            ],
            Sorts = [new ReportSortDefinition { ColumnId = "id" }],
        };
    }

    private static ReportQueryDefinition Orders(IList<ReportFilterDefinition> filters)
    {
        return new ReportQueryDefinition
        {
            DataSets = [new ReportDataSetReference { Alias = "o", Source = "Memory", DataSet = "Order" }],
            Columns = [new ReportColumnDefinition { Id = "id", Field = "o.Id", Label = "Id" }],
            Filters = filters,
            Sorts = [new ReportSortDefinition { ColumnId = "id" }],
        };
    }

    private static ReportQueryDefinition RevenueByCustomer()
    {
        var query = CustomersWithOrders();
        query.Columns =
        [
            new ReportColumnDefinition { Id = "customer", Field = "c.Name", Label = "Customer" },
            new ReportColumnDefinition { Id = "revenue", Field = "o.Total", Label = "Revenue", Aggregate = DataAggregate.Sum, Format = "0" },
        ];
        query.Sorts = [new ReportSortDefinition { ColumnId = "customer" }];

        return query;
    }

    private static InMemoryReportDataSource SearchData()
    {
        return new InMemoryReportDataSource()
            .Add(
                "Customer",
                [
                    new DataField("Id", "Id", DataFieldType.Text) { IsIdentifier = true },
                    new DataField("Name", "Name", DataFieldType.Text),
                    new DataField("Region", "Region", DataFieldType.Text),
                    new DataField("Active", "Active", DataFieldType.Boolean),
                    new DataField("Email", "Email", DataFieldType.Text),
                    new DataField("Path", "Path", DataFieldType.Text),
                ],
                ["c1", "A&B Co", "West", true, "sales+us@a-b.example.com", "/customers/a&b"]);
    }
}
