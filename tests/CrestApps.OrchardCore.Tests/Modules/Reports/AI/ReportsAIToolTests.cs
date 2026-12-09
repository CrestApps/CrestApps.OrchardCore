using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.AI;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Designer.ViewModels;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using AgentToolTestContext = CrestApps.OrchardCore.Tests.Agent.AgentToolTestContext;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.AI;

/// <summary>
/// The Reports and Report Builder tools check the permission the report pages check, with the report or view as the
/// resource; run a built-in report for a period and a designed report with its owner's access; cap what they return;
/// never change sharing outside shareReportDesign; never return a share link's address; and do not touch a report
/// changed earlier in the same chat message.
/// </summary>
public sealed class ReportsAIToolTests : IAsyncLifetime
{
    private static readonly string _design = ReportDesignerPermissions.ManageOwnReportDesigns.Name;
    private static readonly string _manageAll = ReportDesignerPermissions.ManageAllReportDesigns.Name;
    private static readonly string _viewAll = ReportDesignerPermissions.ViewAllReportDesigns.Name;
    private static readonly string _groups = ReportDesignerPermissions.ManageReportGroups.Name;
    private static readonly string _sharePublicly = ReportDesignerPermissions.ShareReportsPublicly.Name;
    private static readonly string _viewSales = SalesTestReport.Permission.Name;
    private static readonly string _exportSales = SalesTestReport.ExportPermission.Name;

    private ReportToolHarness _harness;

    public static TheoryData<string> ToolNames => new()
    {
        ListReportsTool.TheName,
        GetReportTool.TheName,
        RunReportTool.TheName,
        ExportReportTool.TheName,
        ListReportDataSetsTool.TheName,
        GetReportDataSetSchemaTool.TheName,
        QueryReportDataTool.TheName,
        SaveReportDesignTool.TheName,
        ShareReportDesignTool.TheName,
        RestoreReportDesignVersionTool.TheName,
        DeleteReportDesignTool.TheName,
        SetReportShareLinkTool.TheName,
        ListReportViewsTool.TheName,
        SaveReportViewTool.TheName,
        DeleteReportViewTool.TheName,
        ListReportGroupsTool.TheName,
        SaveReportGroupTool.TheName,
        DeleteReportGroupTool.TheName,
    };

    public async ValueTask InitializeAsync()
    {
        _harness = await ReportToolHarness.CreateAsync();

        await _harness.Designs.CreateAsync(ReportToolHarness.Report(), TestContext.Current.CancellationToken);
        await _harness.Views.CreateAsync(new ReportView
        {
            ItemId = "v1",
            DisplayText = "Orders view",
            OwnerId = ReportToolHarness.OwnerId,
            Query = ReportToolHarness.Report().Query,
        }, TestContext.Current.CancellationToken);
        await _harness.Groups.CreateAsync(new ReportGroup { ItemId = "g1", DisplayText = "Sales" }, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Arrange
        var services = _harness.Build(signedIn: false, _design, _manageAll, _viewAll, _groups, _sharePublicly, _viewSales, _exportSales);

        // Act
        var result = await InvokeAsync(toolName, services, AllArguments("r1"));

        // Assert
        Assert.Equal(ReportsAIToolBase.NotAllowedMessage, result);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWithoutItsPermission(string toolName)
    {
        // Arrange: the caller holds no permission and neither owns nor shares the report, the view or the built-in report.
        var services = _harness.Build();
        var id = toolName switch
        {
            ListReportsTool.TheName or GetReportTool.TheName or RunReportTool.TheName or ExportReportTool.TheName => SalesTestReport.Name,
            ListReportViewsTool.TheName or SaveReportViewTool.TheName or DeleteReportViewTool.TheName => "v1",
            ListReportGroupsTool.TheName or SaveReportGroupTool.TheName or DeleteReportGroupTool.TheName => "g1",
            _ => "r1",
        };

        // Act
        var result = await InvokeAsync(toolName, services, AllArguments(id));

        // Assert
        if (toolName == ListReportsTool.TheName)
        {
            // The list is not refused: it lists only what the caller may open, which is nothing.
            Assert.Equal(0, AgentToolTestContext.ReadJson(result).GetProperty("total").GetInt32());
        }
        else
        {
            Assert.Equal(ReportsAIToolBase.NotAllowedMessage, result);
        }

        Assert.Equal("Sales by customer", (await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken)).DisplayText);
        Assert.NotNull(await _harness.Views.FindByIdAsync("v1", TestContext.Current.CancellationToken));
        Assert.NotNull(await _harness.Groups.FindByIdAsync("g1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ListReports_ListsTheBuiltInReportsAndTheDesignedReportsSharedWithTheCaller()
    {
        // Arrange
        var shared = ReportToolHarness.Report("r2", "Shared with Ada");
        shared.SharedUserNames = [ReportToolHarness.CallerName];
        await _harness.Designs.CreateAsync(shared, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _viewSales);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListReportsTool.TheName, services, new()));

        // Assert
        var ids = json.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString()).ToArray();
        Assert.Equal([SalesTestReport.Name, "r2"], ids);
    }

    [Fact]
    public async Task GetReport_DescribesABuiltInReportsPeriodAndExportFormats()
    {
        // Arrange
        var services = _harness.Build(true, _viewSales, _exportSales);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetReportTool.TheName, services, new() { ["id"] = SalesTestReport.Name }));

        // Assert
        Assert.Equal("builtIn", json.GetProperty("kind").GetString());
        Assert.Equal("last7", json.GetProperty("defaultPeriod").GetString());
        Assert.True(json.GetProperty("acceptsAllTime").GetBoolean());
        Assert.Equal("csv", json.GetProperty("exportFormats")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task GetReport_LeavesOutTheShareLinks_WithoutThePermissionToShareReportsPublicly()
    {
        // Arrange: the caller owns the report and designs reports.
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetReportTool.TheName, services, new() { ["id"] = "r1", ["include"] = new[] { "definition", "shareLinks" } }));

        // Assert
        Assert.True(json.TryGetProperty("definition", out _));
        Assert.False(json.TryGetProperty("shareLinks", out _));
        Assert.Contains("share reports publicly", json.GetProperty("notIncluded")[0].GetString());
    }

    [Fact]
    public async Task RunReport_RunsABuiltInReportForTheGivenDays_AndCapsTheRows()
    {
        // Arrange
        var services = _harness.Build(true, _viewSales);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(RunReportTool.TheName, services, new() { ["id"] = SalesTestReport.Name, ["from"] = "2026-03-01", ["to"] = "2026-03-10", ["maxRows"] = 3 }));

        // Assert
        Assert.StartsWith("2026-03-01T00:00:00", json.GetProperty("period").GetProperty("from").GetString());
        Assert.StartsWith("2026-03-10T23:59:59", json.GetProperty("period").GetProperty("to").GetString());
        var table = json.GetProperty("sections")[1];
        Assert.Equal(10, table.GetProperty("rowCount").GetInt32());
        Assert.Equal(3, table.GetProperty("rows").GetArrayLength());
        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.Equal("2026-03-01", json.GetProperty("appliedFilters").GetProperty("period").GetProperty("requestedFrom").GetString());
        Assert.Contains("only the period", json.GetProperty("filtersNote").GetString());
    }

    [Fact]
    public async Task RunReport_SaysWhenTheDesignedReportCouldNotApplyThePeriod()
    {
        // Arrange: the report has no date filter its viewers can change.
        var report = ReportToolHarness.Report();
        report.SharedRoles = ["Authenticated"];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(RunReportTool.TheName, services, new() { ["id"] = "r1", ["from"] = "2026-01-01", ["to"] = "2026-01-31" }));

        // Assert
        Assert.False(json.GetProperty("appliedFilters").TryGetProperty("period", out _));
        Assert.Equal(0, json.GetProperty("appliedFilters").GetProperty("filters").GetArrayLength());
        Assert.Contains("period was not applied", json.GetProperty("notApplied")[0].GetString());
    }

    [Fact]
    public async Task BuiltInFieldsAreDiscoveredAndBoundBeforeRunningTheReport()
    {
        _harness.FilterEditor = new FilterEditor();
        var services = _harness.Build(true, _viewSales);
        var details = AgentToolTestContext.ReadJson(await InvokeAsync(GetReportTool.TheName, services, new() { ["id"] = SalesTestReport.Name }));
        Assert.Equal("Region", details.GetProperty("builtInFilters")[0].GetString());

        await InvokeAsync(RunReportTool.TheName, services, new()
        {
            ["id"] = SalesTestReport.Name,
            ["builtInFilters"] = JsonElement.Parse("""{"ReportFilter":{"Region":"West"}}"""),
            ["from"] = "2026-03-01",
            ["to"] = "2026-03-10",
        });

        var filter = services.GetRequiredService<SalesTestReport>().LastFilter;
        Assert.True(filter.HasExplicitFilters);
        Assert.Equal("West", filter.GetOrDefault<string>("Region"));
        Assert.Equal(10, filter.GetDateRange().ToUtc.Value.Day);
    }

    [Fact]
    public async Task InvalidBuiltInFieldsNeverRunAnUnfilteredReport()
    {
        _harness.FilterEditor = new FilterEditor();
        var services = _harness.Build(true, _viewSales);
        var result = await InvokeAsync(RunReportTool.TheName, services, new()
        {
            ["id"] = SalesTestReport.Name,
            ["builtInFilters"] = JsonElement.Parse("""{"unknown":true}"""),
        });

        Assert.Contains("Unknown field", result);
        Assert.Null(services.GetRequiredService<SalesTestReport>().LastFilter);
    }

    private sealed class FilterEditor : IAIFilterEditor
    {
        public Task<(object Sections, object Errors)> BindAsync<T>(T filter, JsonObject changes, params string[] reserved) where T : class
        {
            Assert.Contains("From", reserved);
            object error = null;

            if (changes?["ReportFilter"]?["Region"] is JsonNode region)
            {
                Assert.IsType<ReportFilter>(filter).Set("Region", region.GetValue<string>());
            }
            else if (changes is not null)
            {
                error = "Unknown field";
            }

            return Task.FromResult<(object, object)>((new[] { "Region" }, error));
        }
    }

    [Fact]
    public async Task RunReport_RefusesFiltersOnABuiltInReport()
    {
        // Arrange
        var services = _harness.Build(true, _viewSales);

        // Act
        var result = await InvokeAsync(RunReportTool.TheName, services, new() { ["id"] = SalesTestReport.Name, ["filters"] = new Dictionary<string, string[]> { ["profile"] = ["x"] } });

        // Assert
        Assert.Contains("only the period", result);
    }

    [Fact]
    public async Task RunReport_RunsADesignedReportSharedWithTheCaller_WithItsOwnersAccess()
    {
        // Arrange
        var report = ReportToolHarness.Report();
        report.SharedRoles = ["Authenticated"];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(RunReportTool.TheName, services, new() { ["id"] = "r1" }));

        // Assert: a report without visuals shows one table of every column.
        Assert.Equal("designed", json.GetProperty("kind").GetString());
        Assert.Equal(3, json.GetProperty("rowCount").GetInt32());
        var table = json.GetProperty("sections")[0];
        Assert.Equal("table", table.GetProperty("kind").GetString());
        Assert.Equal(2, table.GetProperty("columns").GetArrayLength());
    }

    [Fact]
    public async Task RunReport_ReturnsOnlyWhatADesignedReportsVisualsShow()
    {
        // Arrange: the query reads the totals, but the report's only table shows the names.
        var report = ReportToolHarness.Report();
        report.SharedRoles = ["Authenticated"];
        report.Visuals = [new ReportVisualDefinition { Id = "names", Type = ReportVisualType.Table, ColumnIds = ["name"] }];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build();

        // Act
        var result = await InvokeAsync(RunReportTool.TheName, services, new() { ["id"] = "r1" });

        // Assert
        var table = AgentToolTestContext.ReadJson(result).GetProperty("sections")[0];
        Assert.Equal(1, table.GetProperty("columns").GetArrayLength());
        Assert.Contains("Acme", result);
        Assert.DoesNotContain("300", result);
        Assert.DoesNotContain("150", result);
    }

    [Fact]
    public async Task RunReport_RefusesAFilterTheDesignedReportDoesNotExpose()
    {
        // Arrange
        var services = _harness.Build(true, _viewAll);

        // Act
        var result = await InvokeAsync(RunReportTool.TheName, services, new() { ["id"] = "r1", ["filters"] = new Dictionary<string, string[]> { ["region"] = ["West"] } });

        // Assert
        Assert.Contains("no filters its viewers can change", result);
    }

    [Fact]
    public async Task ExportReport_ReturnsTheReportPagesExportAddress_WithThePeriod()
    {
        // Arrange
        var services = _harness.Build(true, _viewSales, _exportSales);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ExportReportTool.TheName, services, new() { ["id"] = SalesTestReport.Name, ["from"] = "2026-03-01", ["to"] = "2026-03-10" }));

        // Assert
        var url = json.GetProperty("downloadUrl").GetString();
        Assert.StartsWith("/Admin/Reports/view/salesTest/export/csv?", url);
        Assert.Contains("ReportFilter.From=2026-03-01T00%3A00%3A00", url);
        Assert.Contains("ReportFilter.To=2026-03-10T23%3A59%3A59", url);
        Assert.Contains("ReportFilter.Range=custom", url);
        Assert.Equal("salesTest-20260301-to-20260310.csv", json.GetProperty("fileName").GetString());
    }

    [Fact]
    public async Task ExportReport_RefusesACallerWithoutTheExportPermission()
    {
        // Arrange
        var services = _harness.Build(true, _viewSales);

        // Act
        var result = await InvokeAsync(ExportReportTool.TheName, services, new() { ["id"] = SalesTestReport.Name });

        // Assert
        Assert.Equal(ReportsAIToolBase.NotAllowedMessage, result);
    }

    [Fact]
    public async Task ExportReport_SendsEveryExposedFilterOfADesignedReport_AsTheFilterFormDoes()
    {
        // Arrange
        var report = ReportToolHarness.Report();
        report.Query.Filters =
        [
            new ReportFilterDefinition { Id = "region", Field = "c.Region", Operator = DataFilterOperator.In, Exposed = true, Control = ReportFilterControl.MultiSelect, Values = ["West"] },
            new ReportFilterDefinition { Id = "placed", Field = "o.PlacedUtc", Operator = DataFilterOperator.Between, Exposed = true, Control = ReportFilterControl.DateRange },
        ];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _viewAll);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ExportReportTool.TheName, services, new() { ["id"] = "r1", ["format"] = "csv", ["from"] = "2026-01-01", ["to"] = "2026-01-31" }));

        // Assert
        var url = json.GetProperty("downloadUrl").GetString();
        Assert.StartsWith("/Admin/reports/designs/r1/export/csv?applied=1", url);
        Assert.Contains("f.region=West", url);
        Assert.Contains("f.placed.from=2026-01-01", url);
        Assert.Contains("f.placed.to=2026-01-31", url);
        Assert.Equal("placed", json.GetProperty("periodFilter").GetString());
    }

    [Fact]
    public async Task ListReportDataSets_ListsTheDataSetsOfEachSource()
    {
        // Arrange
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListReportDataSetsTool.TheName, services, new() { ["query"] = "ord" }));

        // Assert
        var item = Assert.Single(json.GetProperty("items").EnumerateArray());
        Assert.Equal("Memory", item.GetProperty("source").GetString());
        Assert.Equal("Order", item.GetProperty("name").GetString());
    }

    [Fact]
    public async Task GetReportDataSetSchema_ReturnsTheFields_AndSaysWhenTheDataSetIsUnknown()
    {
        // Arrange
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetReportDataSetSchemaTool.TheName, services, new() { ["source"] = "Memory", ["dataSet"] = "Order", ["includeFunctions"] = false }));
        var missing = await InvokeAsync(GetReportDataSetSchemaTool.TheName, services, new() { ["source"] = "Nope", ["dataSet"] = "Order" });

        // Assert
        Assert.Contains(json.GetProperty("fields").EnumerateArray(), field => field.GetProperty("name").GetString() == "Total" && field.GetProperty("dataType").GetString() == "Decimal");
        Assert.Contains("There is no data source 'Nope'", missing);
    }

    [Fact]
    public async Task QueryReportData_GroupsAndSums_WithTheCallersAccess()
    {
        // Arrange
        var services = _harness.Build(true, _design);
        var query = JsonSerializer.SerializeToElement(new
        {
            dataSets = new[] { new { alias = "o", source = "Memory", dataSet = "Order" } },
            columns = new object[]
            {
                new { id = "customer", field = "o.CustomerId" },
                new { id = "total", field = "o.Total", aggregate = "Sum" },
            },
            sorts = new[] { new { columnId = "total", descending = true } },
        });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(QueryReportDataTool.TheName, services, new() { ["query"] = query }));
        var invalid = await InvokeAsync(QueryReportDataTool.TheName, services, new() { ["query"] = JsonSerializer.SerializeToElement(new { columns = Array.Empty<object>() }) });

        // Assert
        Assert.Equal(4, json.GetProperty("rowCount").GetInt32());
        Assert.Equal("c2", json.GetProperty("rows")[0][0].GetString());
        Assert.Equal(300m, json.GetProperty("rows")[0][1].GetDecimal());
        Assert.Equal("o", json.GetProperty("query").GetProperty("dataSets")[0].GetProperty("alias").GetString());
        Assert.False(json.GetProperty("truncated").GetBoolean());
        Assert.True(json.GetProperty("totalsAvailable").GetBoolean());
        Assert.Contains("reads no data set", invalid);
    }

    [Fact]
    public async Task QueryReportData_WhenTheRowsAreCut_SaysTheResultIsTruncated_AndThatTotalsCannotBeGiven()
    {
        // Arrange
        var services = _harness.Build(true, _design);
        var query = JsonSerializer.SerializeToElement(new
        {
            dataSets = new[] { new { alias = "o", source = "Memory", dataSet = "Order" } },
            columns = new object[]
            {
                new { field = "o.CustomerId" },
                new { field = "o.Total", aggregate = "Sum" },
            },
        });

        // Act
        var result = await InvokeAsync(QueryReportDataTool.TheName, services, new() { ["query"] = query, ["maxRows"] = 2 });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.False(json.GetProperty("totalsAvailable").GetBoolean());
        Assert.Equal(2, json.GetProperty("rows").GetArrayLength());
        Assert.Contains("Do not state totals", json.GetProperty("note").GetString());

        // The ids the model left out are filled in and echoed, so the answer can say exactly what ran.
        Assert.Equal("c1", json.GetProperty("query").GetProperty("columns")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task SaveReportDesign_CreatesAndPublishesAReport_SharedWithNobody()
    {
        // Arrange
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportDesignTool.TheName, services, new()
        {
            ["title"] = "Monthly sales",
            ["group"] = "Sales",
            ["query"] = JsonSerializer.SerializeToElement(ReportToolHarness.Report().Query, CrestApps.OrchardCore.Reports.Designer.ViewModels.ReportDesignerJson.Options),
        }));

        // Assert
        Assert.True(json.GetProperty("saved").GetBoolean());
        var saved = await _harness.Designs.FindByIdAsync(json.GetProperty("id").GetString(), TestContext.Current.CancellationToken);
        Assert.Equal(ReportToolHarness.CallerId, saved.OwnerId);
        Assert.Equal("g1", saved.GroupId);
        Assert.Empty(saved.SharedUserNames);
        Assert.Empty(saved.SharedRoles);
        Assert.Equal(1, json.GetProperty("versionNumber").GetInt32());
    }

    [Fact]
    public async Task SaveReportDesign_ChangingAReport_KeepsWhoItIsSharedWith()
    {
        // Arrange
        var report = ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId);
        report.SharedUserNames = ["Jane"];
        report.SharedRoles = ["Sales Manager"];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportDesignTool.TheName, services, new() { ["id"] = "r1", ["title"] = "Renamed" }));

        // Assert
        Assert.True(json.GetProperty("saved").GetBoolean());
        var saved = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);
        Assert.Equal("Renamed", saved.DisplayText);
        Assert.Equal(["Jane"], saved.SharedUserNames);
        Assert.Equal(["Sales Manager"], saved.SharedRoles);
    }

    [Fact]
    public async Task SaveReportDesign_ChangingAReport_KeepsTheDesignerSettingsAColumnFilterOrVisualLeavesOut()
    {
        // Arrange: a report built in the designer, with settings a model rarely sends back (#1258, #1389).
        var report = ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId);
        report.Query.Columns[0].Link = new ReportColumnLink { Url = "/Admin/customers/{value}", OpenInNewTab = true };
        report.Query.Columns[0].Colors = new ReportColumnColors { HeaderColor = "#ffffff", HeaderBackgroundColor = "#003366" };
        report.Query.Columns[1].ShowAs = ReportShowAs.PercentOfTotal;
        report.Query.Filters =
        [
            new ReportFilterDefinition
            {
                Id = "region",
                Field = "c.Region",
                Operator = DataFilterOperator.In,
                Exposed = true,
                Control = ReportFilterControl.MultiSelect,
                AllowExclude = true,
                OptionSource = new ReportFilterOptionSource
                {
                    Kind = ReportFilterOptionKind.List,
                    Items = [new ReportFilterListItem { Value = "West", Text = "West coast" }],
                },
            },
        ];
        report.Containers = [new ReportContainerDefinition { Id = "box", Title = "Sales" }];
        report.Visuals = [new ReportVisualDefinition { Id = "t1", Type = ReportVisualType.Table, ContainerId = "box", AllowSorting = true, ShowSubtotals = true, ShowTotals = true }];
        report.RunOnRequest = true;
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);
        var query = JsonSerializer.SerializeToElement(new
        {
            dataSets = report.Query.DataSets,
            joins = report.Query.Joins,
            columns = new object[]
            {
                new { id = "name", field = "c.Name", label = "Customer" },
                new { id = "total", field = "o.Total", aggregate = "Sum" },
            },
            filters = new object[]
            {
                new { id = "region", field = "c.Region", @operator = "In", exposed = true, control = "MultiSelect", label = "Region" },
            },
        }, ReportDesignerJson.Options);
        var visuals = JsonSerializer.SerializeToElement(new object[] { new { id = "t1", type = "Table", title = "Orders" } }, ReportDesignerJson.Options);

        // Act: the change names each column, filter and visual by id, without the designer's other settings.
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportDesignTool.TheName, services, new() { ["id"] = "r1", ["query"] = query, ["visuals"] = visuals }));

        // Assert: what the change gave is saved, and what it left out is kept.
        Assert.True(json.GetProperty("saved").GetBoolean(), json.ToString());
        var saved = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);
        var name = Assert.Single(saved.Query.Columns, column => column.Id == "name");
        var total = Assert.Single(saved.Query.Columns, column => column.Id == "total");
        var filter = Assert.Single(saved.Query.Filters);
        var visual = Assert.Single(saved.Visuals);

        Assert.Equal("Customer", name.Label);
        Assert.Equal("/Admin/customers/{value}", name.Link?.Url);
        Assert.True(name.Link.OpenInNewTab);
        Assert.Equal("#003366", name.Colors?.HeaderBackgroundColor);
        Assert.Equal(ReportShowAs.PercentOfTotal, total.ShowAs);
        Assert.Equal("Region", filter.Label);
        Assert.True(filter.AllowExclude);
        Assert.Equal("West coast", Assert.Single(filter.OptionSource.Items).Text);
        Assert.Equal("Orders", visual.Title);
        Assert.True(visual.AllowSorting);
        Assert.True(visual.ShowSubtotals);
        Assert.Equal("box", visual.ContainerId);
        Assert.Equal("box", Assert.Single(saved.Containers).Id);
        Assert.True(saved.RunOnRequest);
    }

    [Fact]
    public async Task SaveReportDesign_SetsTheDesignerSettingsAModelGives_AndAColumnWithANewIdIsTakenAsGiven()
    {
        // Arrange
        var report = ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId);
        report.Query.Columns[0].Link = new ReportColumnLink { Url = "/Admin/customers/{value}" };
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);
        var query = JsonSerializer.SerializeToElement(new
        {
            dataSets = report.Query.DataSets,
            joins = report.Query.Joins,
            columns = new object[]
            {
                new { id = "name", field = "c.Name", link = (object)null },
                new { id = "share", field = "o.Total", aggregate = "Sum", showAs = "PercentOfTotal" },
            },
        }, ReportDesignerJson.Options);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportDesignTool.TheName, services, new() { ["id"] = "r1", ["query"] = query, ["runOnRequest"] = true }));

        // Assert
        Assert.True(json.GetProperty("saved").GetBoolean(), json.ToString());
        var saved = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);
        Assert.Null(Assert.Single(saved.Query.Columns, column => column.Id == "name").Link);
        Assert.Equal(ReportShowAs.PercentOfTotal, Assert.Single(saved.Query.Columns, column => column.Id == "share").ShowAs);
        Assert.DoesNotContain(saved.Query.Columns, column => column.Id == "total");
        Assert.True(saved.RunOnRequest);
    }

    [Fact]
    public void RunArguments_TurnAroundAndSortOnlyWhereTheReportAllowsIt_AndSetTheRunOptions()
    {
        // Arrange
        var report = ReportToolHarness.Report();
        report.Query.Filters =
        [
            new ReportFilterDefinition { Id = "region", Field = "c.Region", Operator = DataFilterOperator.In, Exposed = true, Control = ReportFilterControl.MultiSelect, AllowExclude = true },
            new ReportFilterDefinition { Id = "name", Field = "c.Name", Operator = DataFilterOperator.In, Exposed = true, Control = ReportFilterControl.MultiSelect },
        ];
        report.Visuals =
        [
            new ReportVisualDefinition { Id = "sortable", Type = ReportVisualType.Table, AllowSorting = true },
            new ReportVisualDefinition { Id = "fixed", Type = ReportVisualType.Table },
        ];

        var good = new ReportRunArguments { Exclude = ["region"], Sort = new(StringComparer.Ordinal) { ["sortable"] = "-total" } };

        // Act
        var options = good.ApplyTo(new ReportRunOptions());

        // Assert
        Assert.Null(good.CheckFor(report));
        Assert.Equal(["region"], options.ExcludedFilterIds);
        Assert.Equal(("total", true), (options.Sorts["sortable"].ColumnId, options.Sorts["sortable"].Descending));
        Assert.Contains("can't be turned around", new ReportRunArguments { Exclude = ["name"] }.CheckFor(report), StringComparison.Ordinal);
        Assert.Contains("not a table its viewers can sort", new ReportRunArguments { Sort = new(StringComparer.Ordinal) { ["fixed"] = "total" } }.CheckFor(report), StringComparison.Ordinal);
        Assert.Contains("no column 'missing'", new ReportRunArguments { Sort = new(StringComparer.Ordinal) { ["sortable"] = "missing" } }.CheckFor(report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportReport_SendsAFilterTurnedAroundAndATablesSort_AsTheReportPageDoes()
    {
        // Arrange
        var report = ReportToolHarness.Report();
        report.Query.Filters =
        [
            new ReportFilterDefinition { Id = "region", Field = "c.Region", Operator = DataFilterOperator.In, Exposed = true, Control = ReportFilterControl.MultiSelect, AllowExclude = true },
        ];
        report.Visuals = [new ReportVisualDefinition { Id = "t1", Type = ReportVisualType.Table, AllowSorting = true }];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _viewAll);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ExportReportTool.TheName, services, new()
        {
            ["id"] = "r1",
            ["format"] = "csv",
            ["filters"] = new Dictionary<string, string[]> { ["region"] = ["West"] },
            ["exclude"] = new[] { "region" },
            ["sort"] = new Dictionary<string, string> { ["t1"] = "-total" },
        }));

        // Assert
        var url = json.GetProperty("downloadUrl").GetString();
        Assert.Contains("f.region=West", url);
        Assert.Contains("f.region.not=1", url);
        Assert.Contains("sort.t1=-total", url);
    }

    [Fact]
    public async Task SaveReportDesign_RefusesAReportWithUnpublishedChangesInTheBuilder()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);
        var history = services.GetRequiredService<ReportDesignHistoryService>();
        var design = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);
        var draft = design.Clone();
        draft.DisplayText = "Work in progress";
        await history.SaveDraftAsync(design, draft, 0, force: false, ReportDesignerPrincipals.User("bob", "Bob"));

        // Act
        var result = await InvokeAsync(SaveReportDesignTool.TheName, services, new() { ["id"] = "r1", ["title"] = "Renamed" });

        // Assert
        Assert.Contains("unpublished changes in the Report Builder by Bob", result);
        Assert.Equal("Sales by customer", (await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken)).DisplayText);
    }

    [Fact]
    public async Task ShareReportDesign_SetsTheUsersAndRoles_AndRefusesAnUnknownUser()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);

        // Act
        var refused = await InvokeAsync(ShareReportDesignTool.TheName, services, new() { ["id"] = "r1", ["users"] = new[] { "jane", "janne" } });
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ShareReportDesignTool.TheName, _harness.Build(true, _design), new() { ["id"] = "r1", ["users"] = new[] { "jane" }, ["roles"] = new[] { "sales manager" } }));

        // Assert
        Assert.Contains("no user named 'janne'", refused);
        Assert.True(json.GetProperty("shared").GetBoolean());
        var saved = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);
        Assert.Equal(["Jane"], saved.SharedUserNames);
        Assert.Equal(["Sales Manager"], saved.SharedRoles);
    }

    [Fact]
    public async Task ShareReportDesign_RefusesAnonymousVisitors_WithoutThePermissionToShareReportsPublicly()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);

        // Act
        var result = await InvokeAsync(ShareReportDesignTool.TheName, services, new() { ["id"] = "r1", ["roles"] = new[] { "Anonymous" } });

        // Assert
        Assert.Contains("not allowed to share reports with anonymous visitors", result);
        Assert.Empty((await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken)).SharedRoles);
    }

    [Fact]
    public async Task RestoreReportDesignVersion_PublishesTheVersion_AndKeepsTheCurrentSharing()
    {
        // Arrange: version 1 was shared with nobody; the report is now shared with Jane and renamed.
        var services = _harness.Build(true, _design);
        var created = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportDesignTool.TheName, services, new()
        {
            ["title"] = "First title",
            ["query"] = JsonSerializer.SerializeToElement(ReportToolHarness.Report().Query, CrestApps.OrchardCore.Reports.Designer.ViewModels.ReportDesignerJson.Options),
        }));
        var id = created.GetProperty("id").GetString();
        await InvokeAsync(SaveReportDesignTool.TheName, _harness.Build(true, _design), new() { ["id"] = id, ["title"] = "Second title" });
        await InvokeAsync(ShareReportDesignTool.TheName, _harness.Build(true, _design), new() { ["id"] = id, ["users"] = new[] { "jane" } });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(RestoreReportDesignVersionTool.TheName, _harness.Build(true, _design), new() { ["id"] = id, ["version"] = 1 }));
        var missing = await InvokeAsync(RestoreReportDesignVersionTool.TheName, _harness.Build(true, _design), new() { ["id"] = id, ["version"] = 99 });

        // Assert
        Assert.True(json.GetProperty("restored").GetBoolean());
        var saved = await _harness.Designs.FindByIdAsync(id, TestContext.Current.CancellationToken);
        Assert.Equal("First title", saved.DisplayText);
        Assert.Equal(["Jane"], saved.SharedUserNames);
        Assert.Contains("has no version 99", missing);
    }

    [Fact]
    public async Task DeleteReportDesign_DeletesTheReportAndItsShareLinks()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        await _harness.SharedLinks.CreateAsync(new global::OrchardCore.DataPipelines.SharedLinks.SharedLinkRequest { Kind = ReportsConstants.SharedLinkKind, ResourceId = "r1", Recipients = ["Jane"] }, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(DeleteReportDesignTool.TheName, services, new() { ["id"] = "r1" }));
        var missing = await InvokeAsync(DeleteReportDesignTool.TheName, _harness.Build(true, _design), new() { ["id"] = "nope" });

        // Assert
        Assert.True(json.GetProperty("deleted").GetBoolean());
        Assert.Null(await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken));
        Assert.Empty(_harness.SharedLinks.Links);
        Assert.Contains("No report you may open has the id 'nope'", missing);
    }

    [Fact]
    public async Task SetReportShareLink_Create_EmailsTheLink_AndNeverReturnsItsAddress()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design, _sharePublicly);

        // Act
        var result = await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "create", ["id"] = "r1", ["recipients"] = new[] { "Jane" }, ["expiresAfterDays"] = 3 });
        var noRecipient = await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "create", ["id"] = "r1", ["recipients"] = Array.Empty<string>() });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var link = Assert.Single(_harness.SharedLinks.Links);
        Assert.Equal("create", json.GetProperty("action").GetString());
        Assert.Equal(link.LinkId, json.GetProperty("linkId").GetString());
        Assert.DoesNotContain("token", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/SharedLinks/", result, StringComparison.Ordinal);
        Assert.Contains("at least one recipient", noRecipient);
    }

    [Fact]
    public async Task SetReportShareLink_Revoke_RevokesTheReportsLink_AndSaysWhenTheLinkIsUnknown()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var created = await _harness.SharedLinks.CreateAsync(new global::OrchardCore.DataPipelines.SharedLinks.SharedLinkRequest { Kind = ReportsConstants.SharedLinkKind, ResourceId = "r1", Recipients = ["Jane"] }, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design, _sharePublicly);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "revoke", ["id"] = "r1", ["linkId"] = created.Link.LinkId }));
        var unknown = await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "revoke", ["id"] = "r1", ["linkId"] = "nope" });
        var noLink = await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "revoke", ["id"] = "r1" });

        // Assert
        Assert.True(json.GetProperty("revoked").GetBoolean());
        Assert.NotNull(created.Link.RevokedUtc);
        Assert.Contains("no share link 'nope'", unknown);
        Assert.Contains("give the link's id in linkId", noLink);
    }

    [Fact]
    public async Task SetReportShareLink_WithAnUnknownAction_ChangesNothing()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design, _sharePublicly);

        // Act
        var result = await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "extend", ["id"] = "r1", ["recipients"] = new[] { "Jane" } });

        // Assert
        Assert.Contains("give action as create or revoke", result);
        Assert.Empty(_harness.SharedLinks.Links);
    }

    [Fact]
    public async Task ListReportViews_ShowsTheQueryOnlyToThoseWhoMayChangeTheView()
    {
        // Arrange
        var services = _harness.Build(true, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListReportViewsTool.TheName, services, new() { ["id"] = "v1" }));

        // Assert
        Assert.False(json.GetProperty("view").GetProperty("canEdit").GetBoolean());
        Assert.False(json.TryGetProperty("query", out _));
    }

    [Fact]
    public async Task SaveReportView_CreatesAView_AndDeleteReportView_RefusesAViewAReportReads()
    {
        // Arrange
        var services = _harness.Build(true, _design);
        var created = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportViewTool.TheName, services, new()
        {
            ["name"] = "Customer totals",
            ["query"] = JsonSerializer.SerializeToElement(ReportToolHarness.Report().Query, CrestApps.OrchardCore.Reports.Designer.ViewModels.ReportDesignerJson.Options),
        }));
        var viewId = created.GetProperty("id").GetString();
        var reader = ReportToolHarness.Report("r3", "Reads the view", ReportToolHarness.CallerId);
        reader.Query.DataSets = [new ReportDataSetReference { Alias = "v", Source = ReportsConstants.ViewsDataSource, DataSet = viewId }];
        await _harness.Designs.CreateAsync(reader, TestContext.Current.CancellationToken);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(DeleteReportViewTool.TheName, _harness.Build(true, _design), new() { ["id"] = viewId }));

        // Assert
        Assert.True(created.GetProperty("saved").GetBoolean());
        Assert.False(json.GetProperty("deleted").GetBoolean());
        Assert.Contains("Reads the view", json.GetProperty("error").GetString());
        Assert.NotNull(await _harness.Views.FindByIdAsync(viewId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReportGroups_AreCreatedListedAndKept_WhileTheyHoldReports()
    {
        // Arrange
        var report = ReportToolHarness.Report();
        report.GroupId = "g1";
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _groups);

        // Act
        var created = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportGroupTool.TheName, services, new() { ["name"] = "Regional", ["parentId"] = "g1" }));
        var duplicate = AgentToolTestContext.ReadJson(await InvokeAsync(SaveReportGroupTool.TheName, services, new() { ["name"] = "regional", ["parentId"] = "g1" }));
        var list = AgentToolTestContext.ReadJson(await InvokeAsync(ListReportGroupsTool.TheName, services, new()));
        var kept = AgentToolTestContext.ReadJson(await InvokeAsync(DeleteReportGroupTool.TheName, services, new() { ["id"] = "g1" }));

        // Assert
        Assert.Equal("Sales / Regional", created.GetProperty("path").GetString());
        Assert.False(duplicate.GetProperty("saved").GetBoolean());
        var sales = list.GetProperty("items").EnumerateArray().First(item => item.GetProperty("id").GetString() == "g1");
        Assert.Equal(1, sales.GetProperty("groupCount").GetInt32());
        Assert.Equal(1, sales.GetProperty("reportCount").GetInt32());
        Assert.False(kept.GetProperty("deleted").GetBoolean());
        Assert.NotNull(await _harness.Groups.FindByIdAsync("g1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AReportChangedEarlierInTheSameMessage_IsNotTouchedAgainUntilTheNextReply()
    {
        // Arrange: one scope, as every tool call of one chat message.
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design, _sharePublicly);
        await InvokeAsync(SaveReportDesignTool.TheName, services, new() { ["id"] = "r1", ["title"] = "Renamed" });

        // Act
        var result = await InvokeAsync(SetReportShareLinkTool.TheName, services, new() { ["action"] = "create", ["id"] = "r1", ["recipients"] = new[] { "Jane" } });

        // Assert
        Assert.Contains("was changed earlier in this message", result);
        Assert.Empty(_harness.SharedLinks.Links);
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(CreateTool(toolName), services, arguments);

    // Arguments that reach every tool's permission check.
    private static Dictionary<string, object> AllArguments(string id)
        => new()
        {
            ["id"] = id,
            ["action"] = "create",
            ["source"] = "Memory",
            ["dataSet"] = "Order",
            ["query"] = JsonSerializer.SerializeToElement(ReportToolHarness.Report().Query, CrestApps.OrchardCore.Reports.Designer.ViewModels.ReportDesignerJson.Options),
            ["title"] = "Changed",
            ["name"] = "Changed",
            ["users"] = new[] { "jane" },
            ["version"] = 1,
            ["recipients"] = new[] { "jane" },
            ["linkId"] = "l1",
        };

    private static AIFunction CreateTool(string toolName)
        => toolName switch
        {
            ListReportsTool.TheName => new ListReportsTool(),
            GetReportTool.TheName => new GetReportTool(),
            RunReportTool.TheName => new RunReportTool(),
            ExportReportTool.TheName => new ExportReportTool(),
            ListReportDataSetsTool.TheName => new ListReportDataSetsTool(),
            GetReportDataSetSchemaTool.TheName => new GetReportDataSetSchemaTool(),
            QueryReportDataTool.TheName => new QueryReportDataTool(),
            SaveReportDesignTool.TheName => new SaveReportDesignTool(),
            ShareReportDesignTool.TheName => new ShareReportDesignTool(),
            RestoreReportDesignVersionTool.TheName => new RestoreReportDesignVersionTool(),
            DeleteReportDesignTool.TheName => new DeleteReportDesignTool(),
            SetReportShareLinkTool.TheName => new SetReportShareLinkTool(),
            ListReportViewsTool.TheName => new ListReportViewsTool(),
            SaveReportViewTool.TheName => new SaveReportViewTool(),
            DeleteReportViewTool.TheName => new DeleteReportViewTool(),
            ListReportGroupsTool.TheName => new ListReportGroupsTool(),
            SaveReportGroupTool.TheName => new SaveReportGroupTool(),
            DeleteReportGroupTool.TheName => new DeleteReportGroupTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName)),
        };
}
