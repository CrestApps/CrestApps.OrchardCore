using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Indexes;
using CrestApps.OrchardCore.Reports.Designer.Jobs;
using CrestApps.OrchardCore.Reports.Designer.Migrations;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Designer.ViewModels;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.DataPipelines.SharedLinks;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Expressions;
using OrchardCore.Localization;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using static CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module.ReportDesignerPrincipals;
using static CrestApps.OrchardCore.Tests.Modules.Reports.Designer.ReportDesignerTestServices;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;

/// <summary>
/// Scheduled views: their stored result is refreshed in the background and read by reports instead of running the
/// view, over a real SQLite store whose tables the module's migration creates.
/// </summary>
public sealed class ReportViewSnapshotTests : IAsyncLifetime
{
    private static readonly DateTime _start = new(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ClaimsPrincipal _designer = User("designer", "Designer");

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"report-view-snapshots-{Guid.NewGuid():N}.db");
    private readonly InMemoryReportDataSource _sales = SalesData();
    private readonly FlakyReportDataSource _flaky = new();
    private readonly ScopedReportDataSource _scoped = new(ReportRowScope.MarkRestricted);
    private readonly ScopedReportDataSource _narrowed = new(ReportRowScope.MarkNarrowed);
    private readonly HttpContextAccessor _httpContextAccessor = new();
    private readonly List<string> _requestUsers = [];
    private readonly List<string> _timeZoneUsers = [];
    private readonly ScopedReportDataSource _orchard;
    private DateTime _now = _start;
    private bool _locked = true;
    private IStore _store;

    public ReportViewSnapshotTests()
    {
        // Records the user of the request at each read.
        _orchard = new ScopedReportDataSource(_ => _requestUsers.Add(RequestUserId()));
    }

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new ReportViewSnapshotIndexProvider()]);

        await _store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var migrations = new ReportViewSnapshotMigrations
        {
            SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction),
        };

        Assert.Equal(1, await migrations.CreateAsync());

        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        // Deleting retries while another test's connection still holds the file under a parallel run.
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task QueryAsync_ScheduledViewWithStoredResult_ReadsTheStoredRowsInsteadOfRunningTheView()
    {
        // Arrange
        await using var services = Services(RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly));
        await RefreshAsync(services, "v1");
        _sales.Queries.Clear();

        // Act
        var table = await QueryAsync(services, "v1", fields: ["revenue"], maxRows: 1);

        // Assert
        Assert.Empty(_sales.Queries);
        Assert.Equal(["revenue"], table.Fields.Select(field => field.Name));
        Assert.Equal(DataFieldType.Decimal, table.Fields[0].Type);
        var row = Assert.Single(table.Rows);
        Assert.Equal(300m, Assert.IsType<decimal>(Assert.Single(row)));
        Assert.True(table.Truncated);
    }

    [Fact]
    public async Task QueryAsync_ScheduledViewWithStoredResult_ServesReportsBuiltOnTheView()
    {
        // Arrange
        await using var services = Services(RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly));
        await RefreshAsync(services, "v1");
        _sales.Queries.Clear();

        await using var scope = services.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<ReportQueryEngine>();
        var query = new ReportQueryDefinition
        {
            DataSets = [new ReportDataSetReference { Alias = "v", Source = ReportsConstants.ViewsDataSource, DataSet = "v1" }],
            Columns = [Column("region", "v.region"), Column("revenue", "v.revenue", DataAggregate.Sum)],
            Sorts = [new ReportSortDefinition { ColumnId = "revenue", Descending = true }],
        };
        var context = Context(_now);
        context.DataSourceContext.User = _designer;

        // Act
        var result = await engine.ExecuteAsync(query, context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_sales.Queries);
        Assert.Equal(["East", 300m], result.Rows[0]);
        Assert.Equal(["West", 170m], result.Rows[1]);
    }

    // SEC-A12: a scheduled view is refreshed as its owner, so its stored rows are the owner's. A data set that returns
    // only the rows its reader may see must not hand the owner's rows to another reader.
    [Fact]
    public async Task QueryAsync_ScheduledViewOverRowRestrictedData_GivesAnotherReaderOnlyTheirRows()
    {
        // Arrange
        await using var services = Services(ScopedView("v1", ReportViewRefreshIntervals.Hourly));
        await RefreshAsync(services, "v1");

        // Act
        var table = await QueryAsync(services, "v1");

        // Assert
        Assert.Equal(["designer"], table.Rows.Select(row => (string)row[0]));
    }

    [Fact]
    public async Task QueryAsync_ScheduledViewOverRowRestrictedData_StillServesTheOwnerTheStoredRows()
    {
        // Arrange
        await using var services = Services(ScopedView("v1", ReportViewRefreshIntervals.Hourly));
        await RefreshAsync(services, "v1");
        _scoped.Reads = 0;

        // Act
        await using var scope = services.CreateAsyncScope();
        var table = await ReportDesignerTestServices.ReadAsync(scope.ServiceProvider.GetRequiredService<ReportViewsDataSource>(), new DataSourceQuery
        {
            DataSet = "v1",
            Fields = new HashSet<string>(StringComparer.Ordinal),
            MaxRows = 1000,
            Context = new DataSourceContext { User = User("owner", "Owner") },
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, _scoped.Reads);
        Assert.Equal(2, table.Rows.Count);
    }

    // A data set that leaves out the same rows for everybody, such as drafts, says so of its own rows only.
    [Theory]
    [InlineData(null, true)]
    [InlineData("narrowed", true)]
    [InlineData("Memory", false)]
    [InlineData(ReportsConstants.ContentsDataSource, false)]
    [InlineData("contents", false)]
    public async Task QueryAsync_ScheduledViewOverDataNarrowedForEverybody_IsShared_UnlessItReadsAnotherSource(string joinedSource, bool isShared)
    {
        // Arrange
        await using var services = Services(NarrowedView("v1", joinedSource));
        await RefreshAsync(services, "v1");

        // Act
        var table = await QueryAsync(services, "v1");

        // Assert: the stored rows are the two the owner reads, and a run of the view gives the reader their own.
        string[] expected = isShared ? ["owner", "designer"] : ["designer"];
        Assert.Equal(expected, table.Rows.Select(row => (string)row[0]));
    }

    [Theory]
    [InlineData(ReportsConstants.ViewsDataSource, ReportsConstants.ContentsDataSource)]
    [InlineData(ReportsConstants.ViewsDataSource, null)]
    [InlineData("reportviews", null)]
    public async Task Refresh_ViewOverAnotherScheduledView_KnowsThatItsDataIsNarrowed(string viewsSource, string joinedSource)
    {
        // Arrange: the inner view is shared, and the outer one reads it, alone or joined to content items.
        var outer = NarrowedView("v2", joinedSource);
        outer.Query.DataSets[0] = new ReportDataSetReference { Alias = "t", Source = viewsSource, DataSet = "v1" };

        if (joinedSource is not null)
        {
            outer.Query.Joins[0].Conditions[0].LeftField = "t.seenBy";
        }

        outer.Query.Columns = [Column("seenBy", "t.seenBy")];
        await using var services = Services(NarrowedView("v1", joinedSource: null), outer);
        await RefreshAsync(services, "v1");
        await RefreshAsync(services, "v2");

        // Act
        var inner = await SnapshotAsync(services, "v1");
        var joined = await SnapshotAsync(services, "v2");

        // Assert: the outer view read the inner one's stored result, once.
        Assert.Equal(1, _narrowed.Reads);
        Assert.False(inner.RowsRestricted);
        Assert.True(joined.RowsNarrowed);
        Assert.True(joined.RowsRestricted);
    }

    [Theory]
    [InlineData(ReportsConstants.ContentsDataSource, false)]
    [InlineData("contents", false)]
    [InlineData("Queries", false)]
    [InlineData("queries", false)]
    [InlineData(ReportsConstants.UsersDataSource, true)]
    public async Task QueryAsync_ScheduledViewOverOrchardCoreData_IsShared_OnlyForUsers(string source, bool isShared)
    {
        // Arrange
        await using var services = Services(OrchardView("v1", source, ReportViewRefreshIntervals.Hourly));
        await RefreshAsync(services, "v1");

        // Act
        var table = await QueryAsync(services, "v1");

        // Assert
        string[] expected = isShared ? ["owner", "designer"] : ["designer"];
        Assert.Equal(expected, table.Rows.Select(row => (string)row[0]));
        Assert.Equal(!isShared, (await SnapshotAsync(services, "v1")).RowsRestricted);
    }

    [Theory]
    [InlineData(ReportsConstants.ContentsDataSource)]
    [InlineData("Queries")]
    public async Task QueryAsync_ScheduledViewOverOrchardCoreData_ServesTheOwnerTheStoredRows(string source)
    {
        // Arrange
        await using var services = Services(OrchardView("v1", source, ReportViewRefreshIntervals.Hourly));
        await RefreshAsync(services, "v1");
        var reads = _orchard.Reads;

        // Act
        var table = await QueryAsync(services, "v1", reader: User("owner", "Owner"));

        // Assert
        Assert.Equal(reads, _orchard.Reads);
        Assert.Equal(["owner", "designer"], table.Rows.Select(row => (string)row[0]));
    }

    [Theory]
    [InlineData("v1", ReportsConstants.ContentsDataSource, false)]
    [InlineData("v1", "Queries", false)]
    [InlineData("v1", ReportsConstants.UsersDataSource, true)]
    [InlineData("v2", ReportsConstants.ContentsDataSource, false)]
    [InlineData("v2", "Queries", false)]
    public async Task QueryAsync_StoredResultThatDoesNotSayWhoseRowsItHolds_FollowsWhatTheViewReads(string viewId, string source, bool isShared)
    {
        // Arrange: v1 reads the source, and v2 reads v1.
        await using var services = Services(OrchardView("v1", source, ReportViewRefreshIntervals.Hourly), ViewOverView("v2", "v1"));
        await RefreshAsync(services, viewId);
        await using (var scope = services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<ReportViewSnapshotStore>();
            var snapshot = await store.FindAsync(viewId);
            snapshot.RowsRestricted = false;
            snapshot.RowsNarrowed = null;
            await store.SaveAsync(snapshot, TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        var table = await QueryAsync(services, viewId);

        // Assert
        string[] expected = isShared ? ["owner", "designer"] : ["designer"];
        Assert.Equal(expected, table.Rows.Select(row => (string)row[0]));
    }

    [Fact]
    public async Task QueryAsync_ScheduledViewOverAViewOfUsers_IsShared()
    {
        // Arrange
        await using var services = Services(OrchardView("v1", ReportsConstants.UsersDataSource, ReportViewRefreshIntervals.Live), ViewOverView("v2", "v1"));
        await RefreshAsync(services, "v2");

        // Act
        var table = await QueryAsync(services, "v2");

        // Assert
        Assert.Equal(["owner", "designer"], table.Rows.Select(row => (string)row[0]));
    }

    [Theory]
    [InlineData(ReportsConstants.ContentsDataSource, ReportViewRefreshIntervals.Live)]
    [InlineData(ReportsConstants.ContentsDataSource, ReportViewRefreshIntervals.Hourly)]
    [InlineData("Queries", ReportViewRefreshIntervals.Live)]
    [InlineData("Queries", ReportViewRefreshIntervals.Hourly)]
    public async Task QueryAsync_ScheduledViewOverAViewOfOrchardCoreData_RunsForAnotherReader(string source, int innerInterval)
    {
        // Arrange
        await using var services = Services(OrchardView("v1", source, innerInterval), ViewOverView("v2", "v1"));

        if (innerInterval > ReportViewRefreshIntervals.Live)
        {
            await RefreshAsync(services, "v1");
        }

        await RefreshAsync(services, "v2");

        // Act
        var table = await QueryAsync(services, "v2");

        // Assert
        Assert.True((await SnapshotAsync(services, "v2")).RowsRestricted);
        Assert.Equal(["designer"], table.Rows.Select(row => (string)row[0]));
    }

    // A saved query looks at the user of the request.
    [Fact]
    public async Task Refresh_ReadsTheDataWithTheOwnerAsTheUserOfTheRequest_ButKeepsTheTimeZone()
    {
        // Arrange
        var httpContext = new DefaultHttpContext { User = _designer };
        _httpContextAccessor.HttpContext = httpContext;
        await using var services = Services(OrchardView("v1", "Queries", ReportViewRefreshIntervals.Hourly));

        // Act
        var result = await RefreshAsync(services, "v1");

        // Assert
        Assert.Equal(ReportViewRefreshStatus.Refreshed, result.Status);
        Assert.Equal(["owner"], _requestUsers);
        Assert.Equal(["designer"], _timeZoneUsers);
        Assert.Same(_designer, httpContext.User);
    }

    [Fact]
    public async Task Refresh_ThatFails_KeepsTheUserOfTheRequest()
    {
        // Arrange
        var httpContext = new DefaultHttpContext { User = _designer };
        _httpContextAccessor.HttpContext = httpContext;
        await using var services = Services(FlakyView("v1", ReportViewRefreshIntervals.Hourly));
        _flaky.Fail = true;

        // Act
        var result = await RefreshAsync(services, "v1");

        // Assert
        Assert.Equal(ReportViewRefreshStatus.Failed, result.Status);
        Assert.Same(_designer, httpContext.User);
    }

    [Fact]
    public async Task QueryAsync_ScheduledViewWithoutStoredResult_RunsTheView()
    {
        // Arrange
        await using var services = Services(RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly));

        // Act
        var table = await QueryAsync(services, "v1");

        // Assert
        Assert.NotEmpty(_sales.Queries);
        Assert.Equal(["region", "revenue"], table.Fields.Select(field => field.Name));
        Assert.Equal(2, table.Rows.Count);
    }

    [Fact]
    public async Task QueryAsync_StoredResultOfAnEarlierVersionOfTheView_IsIgnored()
    {
        // Arrange
        var view = RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly);
        var views = Catalog(view);
        await using var services = Services(views);
        await RefreshAsync(services, "v1");

        // The view changes outside the builder, which would have dropped the stored result.
        var changed = view.Clone();
        changed.Query.Columns.Add(Column("orders", "o.Id", DataAggregate.Count));
        await views.UpdateAsync(changed, TestContext.Current.CancellationToken);
        _sales.Queries.Clear();

        // Act
        var table = await QueryAsync(services, "v1");

        // Assert
        Assert.NotEmpty(_sales.Queries);
        Assert.Equal(["region", "revenue", "orders"], table.Fields.Select(field => field.Name));
    }

    [Fact]
    public async Task BackgroundRefresh_RefreshesOnlyTheScheduledViewsThatAreDue()
    {
        // Arrange
        await using var services = Services(
            RevenueByRegion("never-refreshed", ReportViewRefreshIntervals.Hourly),
            RevenueByRegion("fresh", ReportViewRefreshIntervals.Hourly),
            RevenueByRegion("live", ReportViewRefreshIntervals.Live));
        await RefreshAsync(services, "fresh");
        _now = _start.AddMinutes(10);

        // Act
        await RunBackgroundAsync(services);

        // Assert
        var statuses = await StatusesAsync(services);
        Assert.Equal(_now, statuses["never-refreshed"].RefreshedUtc);
        Assert.Equal(_start, statuses["fresh"].RefreshedUtc);
        Assert.False(statuses.ContainsKey("live"));

        // Act: an hour after its refresh the fresh view is due too.
        _now = _start.AddMinutes(60);
        await RunBackgroundAsync(services);

        // Assert
        statuses = await StatusesAsync(services);
        Assert.Equal(_now, statuses["fresh"].RefreshedUtc);
        Assert.Equal(_start.AddMinutes(10), statuses["never-refreshed"].RefreshedUtc);
    }

    [Fact]
    public async Task BackgroundRefresh_FailingView_KeepsItsRowsAndRecordsTheError_AndTheOtherViewsStillRefresh()
    {
        // Arrange
        await using var services = Services(
            FlakyView("broken", ReportViewRefreshIntervals.Minimum),
            RevenueByRegion("healthy", ReportViewRefreshIntervals.Minimum));
        await RunBackgroundAsync(services);
        _flaky.Fail = true;
        _now = _start.AddMinutes(15);

        // Act (the run fails once the other views are done, so the admin sees it)
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunBackgroundAsync(services));

        // Assert
        var statuses = await StatusesAsync(services);
        Assert.Equal(_start, statuses["broken"].RefreshedUtc);
        Assert.Equal(_now, statuses["broken"].AttemptedUtc);
        Assert.Equal(_now, statuses["broken"].LastErrorUtc);
        Assert.Equal("The view could not be refreshed. The error was logged.", statuses["broken"].LastError);
        Assert.Equal(_now, statuses["healthy"].RefreshedUtc);
        Assert.Null(statuses["healthy"].LastError);

        // The reports that read the failing view keep reading its earlier rows.
        var table = await QueryAsync(services, "broken");
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(1, _flaky.FailedQueries);
    }

    [Fact]
    public async Task Refresh_ViewThatCannotRun_RecordsWhy()
    {
        // Arrange
        await using var services = Services(RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly));
        _sales.DeniedDataSets.Add("Order");

        // Act
        var result = await RefreshAsync(services, "v1");

        // Assert
        Assert.Equal(ReportViewRefreshStatus.Failed, result.Status);
        Assert.Null(result.Snapshot.RefreshedUtc);
        Assert.StartsWith("The view 'Revenue by region' cannot run:", result.Snapshot.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refresh_WhenAnotherNodeIsRefreshingTheView_SkipsIt()
    {
        // Arrange
        await using var services = Services(RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly));
        _locked = false;

        // Act
        var result = await RefreshAsync(services, "v1");

        // Assert
        Assert.Equal(ReportViewRefreshStatus.Busy, result.Status);
        Assert.Empty(await StatusesAsync(services));
    }

    [Fact]
    public async Task Refresh_ViewWhoseOwnerIsGone_RecordsTheError()
    {
        // Arrange
        var view = RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly);
        view.OwnerId = "deleted-user";
        await using var services = Services(view);

        // Act
        var result = await RefreshAsync(services, "v1");

        // Assert
        Assert.Equal(ReportViewRefreshStatus.Failed, result.Status);
        Assert.Equal("The owner of the view 'Revenue by region' no longer exists or is disabled.", result.Snapshot.LastError);
    }

    [Fact]
    public async Task SaveViewAsync_ChangedQuery_DeletesTheStoredResult_ButARenameKeepsIt()
    {
        // Arrange
        var view = RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly);
        var views = Catalog(view);
        await using var services = Services(views);
        await RefreshAsync(services, "v1");

        // Act
        var renamed = await SaveViewAsync(services, views, existing =>
        {
            existing.DisplayText = "Revenue per region";
        });
        var afterRename = await StatusesAsync(services);
        var changed = await SaveViewAsync(services, views, existing =>
        {
            existing.Query.Columns.Add(Column("orders", "o.Id", DataAggregate.Count));
        });

        // Assert
        Assert.True(renamed.Saved);
        Assert.True(afterRename.ContainsKey("v1"));
        Assert.True(changed.Saved);
        Assert.Empty(await StatusesAsync(services));
    }

    [Fact]
    public async Task SaveViewAsync_NormalizesTheSchedule_AndALiveViewLosesItsStoredResult()
    {
        // Arrange
        var view = RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly);
        var views = Catalog(view);
        await using var services = Services(views);
        await RefreshAsync(services, "v1");

        // Act
        await SaveViewAsync(services, views, existing => existing.RefreshIntervalMinutes = 5);
        var shortened = (await views.FindByIdAsync("v1", TestContext.Current.CancellationToken)).RefreshIntervalMinutes;
        var keptWhileScheduled = (await StatusesAsync(services)).ContainsKey("v1");
        await SaveViewAsync(services, views, existing => existing.RefreshIntervalMinutes = -1);

        // Assert
        Assert.Equal(ReportViewRefreshIntervals.Minimum, shortened);
        Assert.True(keptWhileScheduled);
        Assert.Equal(ReportViewRefreshIntervals.Live, (await views.FindByIdAsync("v1", TestContext.Current.CancellationToken)).RefreshIntervalMinutes);
        Assert.Empty(await StatusesAsync(services));
    }

    [Fact]
    public async Task DeleteViewAsync_DeletesTheStoredResult()
    {
        // Arrange
        var views = Catalog(RevenueByRegion("v1", ReportViewRefreshIntervals.Hourly));
        await using var services = Services(views);
        await RefreshAsync(services, "v1");

        // Act
        await using (var scope = services.CreateAsyncScope())
        {
            var designService = DesignService(scope.ServiceProvider, views);
            await designService.DeleteViewAsync(await views.FindByIdAsync("v1", TestContext.Current.CancellationToken));
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Empty(await StatusesAsync(services));
    }

    [Fact]
    public async Task StoredValues_ReadBackWithTheClrTypesOfTheirFields()
    {
        // Arrange
        var placed = new DateTime(2026, 2, 5, 9, 30, 15, DateTimeKind.Utc);
        var table = new DataRowSet
        {
            Fields =
            [
                new DataField("count", "Count", DataFieldType.Integer),
                new DataField("total", "Total", DataFieldType.Decimal),
                new DataField("active", "Active", DataFieldType.Boolean),
                new DataField("placed", "Placed", DataFieldType.DateTime),
                new DataField("name", "Name", DataFieldType.Text),
                new DataField("day", "Day", DataFieldType.Date),
            ],
            Rows =
            [
                [9_007_199_254_740_993L, 12.50m, true, placed, "Acme \"Corp\"", new DateTime(2026, 2, 5)],
                [0L, -0.125m, false, null, null, null],
            ],
        };
        var snapshot = new ReportViewSnapshot { ViewId = "v1", AttemptedUtc = _now, RefreshedUtc = _now };
        ReportViewSnapshotData.Fill(snapshot, table, maxRows: 100);

        await using (var session = _store.CreateSession())
        {
            await new ReportViewSnapshotStore(session).SaveAsync(snapshot, TestContext.Current.CancellationToken);
        }

        // Act
        DataRowSet read;

        await using (var session = _store.CreateSession())
        {
            read = ReportViewSnapshotData.ToTable(await new ReportViewSnapshotStore(session).FindAsync("v1"), null, maxRows: 100);
        }

        // Assert
        var first = read.Rows[0];
        Assert.Equal(9_007_199_254_740_993L, Assert.IsType<long>(first[0]));
        Assert.Equal(12.50m, Assert.IsType<decimal>(first[1]));
        Assert.True(Assert.IsType<bool>(first[2]));
        var date = Assert.IsType<DateTime>(first[3]);
        Assert.Equal(DateTimeKind.Utc, date.Kind);
        Assert.Equal(placed, date);
        Assert.Equal("Acme \"Corp\"", Assert.IsType<string>(first[4]));
        Assert.Equal(new DateTime(2026, 2, 5), Assert.IsType<DateTime>(first[5]));

        var second = read.Rows[1];
        Assert.Equal(0L, Assert.IsType<long>(second[0]));
        Assert.Equal(-0.125m, Assert.IsType<decimal>(second[1]));
        Assert.False(Assert.IsType<bool>(second[2]));
        Assert.Null(second[3]);
        Assert.Null(second[4]);
        Assert.False(read.Truncated);
    }

    [Fact]
    public void DesignerPayload_CarriesTheRefreshSchedule()
    {
        // Arrange
        var view = RevenueByRegion("v1", ReportViewRefreshIntervals.EverySixHours);

        // Act
        var json = System.Text.Json.JsonSerializer.Serialize(ReportDesignerPayload.From(view), ReportDesignerJson.Options);
        var payload = System.Text.Json.JsonSerializer.Deserialize<ReportDesignerPayload>(json, ReportDesignerJson.Options);

        // Assert
        Assert.Contains("\"refreshIntervalMinutes\":360", json, StringComparison.Ordinal);
        Assert.Equal(ReportViewRefreshIntervals.EverySixHours, payload.ToView().RefreshIntervalMinutes);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-30, 0)]
    [InlineData(1, 15)]
    [InlineData(15, 15)]
    [InlineData(60, 60)]
    [InlineData(1440, 1440)]
    public void Normalize_ClampsSchedulesToTheShortestOne(int requested, int expected)
    {
        // Act & Assert
        Assert.Equal(expected, ReportViewRefreshIntervals.Normalize(requested));
    }

    private string RequestUserId()
        => _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

    // Orchard runs a background task with a scoped service provider of the tenant.
    private static async Task RunBackgroundAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        await new ReportViewSnapshotJob().RunAsync(scope.ServiceProvider, TestContext.Current.CancellationToken);
    }

    private static async Task<ReportViewRefreshResult> RefreshAsync(ServiceProvider services, string viewId)
    {
        await using var scope = services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ReportViewSnapshotRefresher>()
            .RefreshAsync(viewId, onlyWhenDue: false, TestContext.Current.CancellationToken);
    }

    private static async Task<DataRowSet> QueryAsync(ServiceProvider services, string viewId, string[] fields = null, int maxRows = 1000, ClaimsPrincipal reader = null)
    {
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider.GetRequiredService<ReportViewsDataSource>();

        return await ReportDesignerTestServices.ReadAsync(source, new DataSourceQuery
        {
            DataSet = viewId,
            Fields = new HashSet<string>(fields ?? [], StringComparer.Ordinal),
            MaxRows = maxRows,
            Context = new DataSourceContext { User = reader ?? _designer },
        }, TestContext.Current.CancellationToken);
    }

    private static async Task<IReadOnlyDictionary<string, ReportViewSnapshotStatus>> StatusesAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ReportViewSnapshotStore>().ListStatusesAsync();
    }

    private static async Task<ReportSaveResult> SaveViewAsync(ServiceProvider services, Catalog<ReportView> views, Action<ReportView> change)
    {
        await using var scope = services.CreateAsyncScope();
        var existing = await views.FindByIdAsync("v1", TestContext.Current.CancellationToken);
        var incoming = existing.Clone();

        change(incoming);

        var result = await DesignService(scope.ServiceProvider, views).SaveViewAsync(incoming, existing.Clone(), _designer);

        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    private static ReportDesignService DesignService(IServiceProvider services, Catalog<ReportView> views)
    {
        var clock = services.GetRequiredService<IClock>();

        return new ReportDesignService(
            Catalog<ReportDesign>(),
            views,
            Catalog<ReportGroup>(),
            new InMemorySharedLinkManager(),
            services.GetRequiredService<ReportViewSnapshotStore>(),
            services.GetRequiredService<ReportQueryPlanner>(),
            DocumentBuilder(),
            clock,
            new PassThroughStringLocalizer<ReportDesignService>());
    }

    private ServiceProvider Services(params ReportView[] views)
    {
        return Services(Catalog(views));
    }

    private ServiceProvider Services(Catalog<ReportView> views)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddOptions();
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => _now);

        var timeZone = new Mock<ITimeZone>();
        timeZone.SetupGet(value => value.TimeZoneId).Returns("UTC");
        clock.Setup(value => value.GetTimeZone("UTC")).Returns(timeZone.Object);

        // Records whose time zone the local clock looks for.
        var timeZoneSelector = new Mock<ITimeZoneSelector>();
        timeZoneSelector.Setup(value => value.GetTimeZoneAsync()).ReturnsAsync(() =>
        {
            _timeZoneUsers.Add(RequestUserId());

            return new TimeZoneSelectorResult { Priority = 100, TimeZoneId = () => Task.FromResult("UTC") };
        });

        var distributedLock = new Mock<IDistributedLock>();
        distributedLock
            .Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync(() => (_locked ? Mock.Of<ILocker>() : null, _locked));

        var owner = new User { UserId = "owner", UserName = "Owner", IsEnabled = true };
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.FindByIdAsync("owner")).ReturnsAsync(owner);

        var principalFactory = new Mock<IUserClaimsPrincipalFactory<IUser>>();
        principalFactory.Setup(factory => factory.CreateAsync(owner)).ReturnsAsync(User("owner", "Owner"));

        services.AddSingleton(clock.Object);
        services.AddSingleton(timeZoneSelector.Object);
        services.AddScoped<ILocalClock, LocalClock>();
        services.AddSingleton(distributedLock.Object);
        services.AddSingleton(userManager.Object);
        services.AddSingleton(principalFactory.Object);
        services.AddSingleton<IAuthorizationService>(new DesignersOnly("designer", "owner"));
        services.AddSingleton<IHttpContextAccessor>(_httpContextAccessor);
        services.AddSingleton(_store);
        services.AddScoped(_ => _store.CreateSession());
        services.AddSingleton<ICatalog<ReportView>>(views);
        services.AddSingleton(Formatter);
        services.AddSingleton<IExpressionFunctionCatalog>(ExpressionFunctionCatalog.BuiltIn);
        services.AddSingleton<IStringLocalizerFactory, PassThroughStringLocalizerFactory>();

        services
            .AddScoped<ReportViewsDataSource>()
            .AddScoped<IDataSourceManager>(sp => new TestDataSourceManager(
            [
                new TestDataSourceEntry(_sales.SourceName, _sales),
                new TestDataSourceEntry(FlakyReportDataSource.SourceName, _flaky),
                new TestDataSourceEntry(ScopedReportDataSource.SourceName, _scoped),
                new TestDataSourceEntry("Narrowed", _narrowed),
                new TestDataSourceEntry(ReportsConstants.ContentsDataSource, _orchard),
                new TestDataSourceEntry(ReportsConstants.UsersDataSource, _orchard),
                new TestDataSourceEntry("Queries", _orchard),
                new TestDataSourceEntry(ReportsConstants.ViewsDataSource, typeof(ReportViewsDataSource), sp.GetRequiredService<ReportViewsDataSource>),
            ]))
            .AddScoped<ReportQueryPlanner>()
            .AddScoped<ReportQueryEngine>()
            .AddSingleton<ReportQueryGate>()
            .AddScoped(sp => new Lazy<ReportQueryPlanner>(sp.GetRequiredService<ReportQueryPlanner>))
            .AddScoped(sp => new Lazy<ReportQueryEngine>(sp.GetRequiredService<ReportQueryEngine>))
            .AddScoped<ReportExecutionContextFactory>()
            .AddScoped<ReportOwnerPrincipalResolver>()
            .AddScoped<ReportViewRunner>()
            .AddScoped<ReportViewSnapshotStore>()
            .AddScoped<ReportViewSnapshotRefresher>();

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static ReportView RevenueByRegion(string id, int refreshIntervalMinutes)
    {
        var query = CustomersWithOrders();
        query.Columns = [Column("region", "c.Region"), Column("revenue", "o.Total", DataAggregate.Sum)];
        query.Sorts = [new ReportSortDefinition { ColumnId = "revenue", Descending = true }];

        return new ReportView
        {
            ItemId = id,
            DisplayText = "Revenue by region",
            OwnerId = "owner",
            RefreshIntervalMinutes = refreshIntervalMinutes,
            Query = query,
        };
    }

    private static ReportView FlakyView(string id, int refreshIntervalMinutes)
    {
        return new ReportView
        {
            ItemId = id,
            DisplayText = "Flaky",
            OwnerId = "owner",
            RefreshIntervalMinutes = refreshIntervalMinutes,
            Query = new ReportQueryDefinition
            {
                DataSets = [new ReportDataSetReference { Alias = "t", Source = FlakyReportDataSource.SourceName, DataSet = "Things" }],
                Columns = [Column("name", "t.Name")],
            },
        };
    }

    private static ReportView ScopedView(string id, int refreshIntervalMinutes)
    {
        return new ReportView
        {
            ItemId = id,
            DisplayText = "Scoped",
            OwnerId = "owner",
            RefreshIntervalMinutes = refreshIntervalMinutes,
            Query = new ReportQueryDefinition
            {
                DataSets = [new ReportDataSetReference { Alias = "t", Source = ScopedReportDataSource.SourceName, DataSet = "Rows" }],
                Columns = [Column("seenBy", "t.SeenBy")],
            },
        };
    }

    // A view over one of Orchard Core's own data sources.
    private static ReportView OrchardView(string id, string source, int refreshIntervalMinutes)
    {
        var view = ScopedView(id, refreshIntervalMinutes);
        view.Query.DataSets[0].Source = source;

        return view;
    }

    // A scheduled view over another view.
    private static ReportView ViewOverView(string id, string innerId)
    {
        var view = OrchardView(id, ReportsConstants.ViewsDataSource, ReportViewRefreshIntervals.Hourly);
        view.Query.DataSets[0].DataSet = innerId;
        view.Query.Columns = [Column("seenBy", "t.seenBy")];

        return view;
    }

    // A view over the narrowed data, joined to the data of another source when one is given.
    private static ReportView NarrowedView(string id, string joinedSource)
    {
        var view = ScopedView(id, ReportViewRefreshIntervals.Hourly);
        view.Query.DataSets[0].Source = "Narrowed";

        if (joinedSource is not null)
        {
            var isSales = string.Equals(joinedSource, "Memory", StringComparison.OrdinalIgnoreCase);

            view.Query.DataSets.Add(new ReportDataSetReference { Alias = "c", Source = joinedSource, DataSet = isSales ? "Customer" : "Rows" });
            view.Query.Joins.Add(new ReportJoinDefinition
            {
                Alias = "c",
                Type = DataJoinType.Left,
                Conditions = [new ReportJoinCondition { LeftField = "t.SeenBy", RightField = isSales ? "c.Region" : "c.SeenBy" }],
            });
        }

        return view;
    }

    private static async Task<ReportViewSnapshot> SnapshotAsync(ServiceProvider services, string viewId)
    {
        await using var scope = services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ReportViewSnapshotStore>().FindAsync(viewId);
    }

    /// <summary>
    /// A data source that returns only the rows its reader may see, as a data set with row restrictions does, and says of
    /// them what it is told to.
    /// </summary>
    private sealed class ScopedReportDataSource : IDataSource
    {
        public const string SourceName = "Scoped";

        private readonly Action<DataSourceContext> _mark;

        public ScopedReportDataSource(Action<DataSourceContext> mark)
        {
            _mark = mark;
        }

        private static readonly DataSetSchema _schema = new()
        {
            DataSet = new DataSetDescriptor("Rows", "Rows"),
            Fields = [new DataField("SeenBy", "Seen by", DataFieldType.Text)],
        };

        public int Reads { get; set; }

        public static string Name => SourceName;

        public static LocalizationSource DisplayName { get; } = LocalizationSource.Create(SourceName);

        public static LocalizationSource Description { get; } = LocalizationSource.Create(SourceName);

        public Task<IReadOnlyList<DataSetDescriptor>> GetDataSetsAsync(DataSourceContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<DataSetDescriptor>>([_schema.DataSet]);

        public Task<DataSetSchema> GetSchemaAsync(string dataSet, DataSourceContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(dataSet == "Rows" ? _schema : null);

        public async IAsyncEnumerable<DataBatch> ReadAsync(DataSourceQuery query, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();

            Reads++;
            _mark(query.Context);

            var userId = query.Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            object[][] rows = userId == "owner" ? [["owner"], ["designer"]] : [[userId]];

            yield return new DataBatch([.. _schema.Fields], rows);
        }
    }

    /// <summary>
    /// A data source whose rows can start failing, as a database that went away would.
    /// </summary>
    private sealed class FlakyReportDataSource : IDataSource
    {
        public const string SourceName = "Flaky";

        private readonly InMemoryReportDataSource _inner = new InMemoryReportDataSource(SourceName)
            .Add("Things", [new DataField("Name", "Name", DataFieldType.Text)], ["first"], ["second"]);

        public bool Fail { get; set; }

        public int FailedQueries { get; private set; }

        public static string Name => SourceName;

        public static LocalizationSource DisplayName { get; } = LocalizationSource.Create(SourceName);

        public static LocalizationSource Description { get; } = LocalizationSource.Create(SourceName);

        public Task<IReadOnlyList<DataSetDescriptor>> GetDataSetsAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        {
            return _inner.GetDataSetsAsync(context, cancellationToken);
        }

        public Task<DataSetSchema> GetSchemaAsync(string dataSet, DataSourceContext context, CancellationToken cancellationToken = default)
        {
            return _inner.GetSchemaAsync(dataSet, context, cancellationToken);
        }

        public IAsyncEnumerable<DataBatch> ReadAsync(DataSourceQuery query, CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                FailedQueries++;

                throw new InvalidOperationException("The database is not reachable.");
            }

            return _inner.ReadAsync(query, cancellationToken);
        }
    }

    /// <summary>
    /// Grants every permission to the listed users only.
    /// </summary>
    private sealed class DesignersOnly : IAuthorizationService
    {
        private readonly HashSet<string> _userIds;

        public DesignersOnly(params string[] userIds)
        {
            _userIds = new HashSet<string>(userIds, StringComparer.Ordinal);
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
        {
            var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

            return Task.FromResult(userId is not null && _userIds.Contains(userId) ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
        {
            return Task.FromResult(AuthorizationResult.Failed());
        }
    }
}
