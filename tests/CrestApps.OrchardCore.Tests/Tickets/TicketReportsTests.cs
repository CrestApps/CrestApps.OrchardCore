using System.Security.Claims;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Core.Indexes;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Reports;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The ticket reports count only the reader's tickets: a team reader's volume, backlog, response times and service
/// levels come from their teams' tickets, and a reader who may see no ticket gets a report saying so.
/// </summary>
public sealed class TicketReportsTests
{
    [Fact]
    public async Task Volume_CountsTheReadersTickets_AndTheirShareOfTheBacklog()
    {
        // Arrange
        var reader = new ReaderHolder { User = TicketReportDataSourceTests.User("ana") };
        await using var harness = await CreateAsync(reader);
        await TicketReportDataSourceTests.SeedAsync(harness);

        // Act
        var document = await RunAsync<TicketVolumeReport>(harness);

        // Assert
        var metrics = Metrics(document);
        Assert.Equal(ReportFormat.Number(3), metrics["Created"]);
        Assert.Equal(ReportFormat.Number(1), metrics["Solved"]);
        Assert.Equal(ReportFormat.Number(2), metrics["Open now"]);
        Assert.Equal(ReportFormat.Number(1), metrics["Overdue now"]);
        Assert.Equal(ReportFormat.Number(1), metrics["Unassigned now"]);

        var backlog = Assert.Single(document.Sections.Single(section => section.Title == "Backlog at the start of each day").Rows);
        Assert.Equal(["2026-11-02", ReportFormat.Number(2)], backlog.Cells.Take(2));
    }

    [Fact]
    public async Task ResponseTimes_AndServiceLevels_UseTheReadersTickets()
    {
        // Arrange
        var reader = new ReaderHolder { User = TicketReportDataSourceTests.User("ana") };
        await using var harness = await CreateAsync(reader);
        await TicketReportDataSourceTests.SeedAsync(harness);

        // Act
        var times = await RunAsync<TicketResponseTimesReport>(harness);
        var levels = await RunAsync<TicketServiceLevelReport>(harness);

        // Assert
        Assert.Equal(ReportFormat.Duration(90 * 60), Metrics(times)["Median first response (calendar time)"]);
        var levelMetrics = Metrics(levels);
        Assert.Equal(ReportFormat.Number(1), levelMetrics["Targets ended"]);
        Assert.Equal(ReportFormat.Number(1), levelMetrics["Breached"]);
        Assert.Equal(ReportFormat.Percent(0), levelMetrics["Met"]);
    }

    [Fact]
    public async Task ResponseTimes_AndServiceLevels_OverAPeriodWithNoTickets_HaveNoValue()
    {
        // Arrange: a period long before the seeded tickets.
        var reader = new ReaderHolder { User = TicketReportDataSourceTests.User("ana") };
        await using var harness = await CreateAsync(reader);
        await TicketReportDataSourceTests.SeedAsync(harness);
        var filter = new ReportFilter();
        filter.SetDateRange(new ReportDateRange { FromUtc = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc), ToUtc = new DateTime(2001, 1, 31, 0, 0, 0, DateTimeKind.Utc) });

        // Act
        var times = Metrics(await RunAsync<TicketResponseTimesReport>(harness, filter));
        var levels = Metrics(await RunAsync<TicketServiceLevelReport>(harness, filter));

        // Assert: a rate or a median over nothing has no value, so the card says "No data" in place of a dash.
        Assert.Equal(ReportFormat.Number(0), times["Created"]);
        Assert.Null(times["Responded"]);
        Assert.Null(times["Median first response (calendar time)"]);
        Assert.Null(times["Median time to solve (calendar time)"]);
        Assert.Null(times["Solved on first contact"]);
        Assert.Equal(ReportFormat.Number(0), levels["Targets ended"]);
        Assert.Null(levels["Met"]);
    }

    [Theory]
    [InlineData(50, "Reached")]
    [InlineData(51, "Missed")]
    public async Task ServiceLevels_ByPolicy_ShowsTheShareMetBesideThePolicysGoal(int goal, string reached)
    {
        // Arrange (t2's target was breached; t1's ended in time, whatever its elapsed seconds say, so half were met)
        var reader = new ReaderHolder { User = TicketReportDataSourceTests.User("ana") };
        await using var harness = await CreateAsync(reader, new ServiceLevelPolicy { ItemId = "gold", Name = "Gold", AttainmentGoalPercent = goal });
        await TicketReportDataSourceTests.SeedAsync(harness);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            foreach (var timer in await session.Query<ServiceLevelTimer, ServiceLevelTimerIndex>(collection: ServiceLevelsConstants.CollectionName).ListAsync())
            {
                timer.PolicyId = "gold";

                if (timer.ItemId == "s1")
                {
                    timer.State = ServiceLevelTimerState.Completed;
                    timer.EndedUtc = CalendarTestHarness.Now.AddMinutes(-30);
                    timer.ElapsedSeconds = timer.TargetSeconds + 1;
                }

                await session.SaveAsync(timer, false, ServiceLevelsConstants.CollectionName);
            }

            return true;
        });

        // Act
        var levels = await RunAsync<TicketServiceLevelReport>(harness);

        // Assert
        var row = Assert.Single(levels.Sections.Single(section => section.Title == "By policy, target and priority").Rows);
        Assert.Equal(["Gold", "First response", "Any priority", "2", "1", ReportFormat.Percent(0.5), ReportFormat.Percent(goal / 100d), reached], row.Cells);
        Assert.Equal(ReportFormat.Percent(0.5), Metrics(levels)["Met"]);
    }

    [Fact]
    public async Task ServiceLevels_ByAccount_ShowsEachAccountsTargets()
    {
        // Arrange (t2, Contoso's, missed its target; t1 has no account and its target runs)
        var reader = new ReaderHolder { User = TicketReportDataSourceTests.User("ana") };
        await using var harness = await CreateAsync(reader);
        await TicketReportDataSourceTests.SeedAsync(harness);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var t2 = await session.Query<ContentItem, TicketIndex>(index => index.ContentItemId == "t2").FirstOrDefaultAsync();
            t2.Alter<TicketPart>(part => part.AccountId = "contoso");
            await session.SaveAsync(t2);

            return true;
        });

        // Act
        var levels = await RunAsync<TicketServiceLevelReport>(harness);

        // Assert
        var rows = levels.Sections.Single(section => section.Title == "By account").Rows.Select(row => row.Cells).ToList();
        Assert.Equal(["contoso", "1", "1", "0", "1", ReportFormat.Percent(0), "0"], rows.Single(row => row[0] == "contoso"));
        Assert.Equal(["No account", "1", "0", "0", "0", "-", "0"], rows.Single(row => row[0] == "No account"));
    }

    [Fact]
    public async Task AReportRunWithoutARequest_AsAScheduledEmailRunsIt_ShowsTheSubscribersTickets()
    {
        // Arrange
        var reader = new ReaderHolder();
        await using var harness = await CreateAsync(reader);
        await TicketReportDataSourceTests.SeedAsync(harness);

        // Act
        await using var scope = harness.CreateScope();
        var report = ActivatorUtilities.CreateInstance<TicketVolumeReport>(scope.ServiceProvider);
        var document = await report.RunAsync(new ReportContext(new ReportFilter()) { User = TicketReportDataSourceTests.User("ana") }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(ReportFormat.Number(3), Metrics(document)["Created"]);
    }

    [Fact]
    public async Task AReaderWhoMaySeeNoTicket_GetsAReportSayingSo()
    {
        // Arrange
        var reader = new ReaderHolder { User = TicketReportDataSourceTests.User("stranger") };
        await using var harness = await CreateAsync(reader);
        await TicketReportDataSourceTests.SeedAsync(harness);

        // Act
        var document = await RunAsync<TicketPerformanceReport>(harness);

        // Assert
        var section = Assert.Single(document.Sections);
        Assert.Empty(section.Rows);
        Assert.NotNull(section.EmptyMessage);
    }

    private static Task<CalendarTestHarness> CreateAsync(ReaderHolder reader, params ServiceLevelPolicy[] policies)
        => TicketReportDataSourceTests.CreateAsync(services =>
        {
            var accessor = new Mock<IHttpContextAccessor>();
            accessor.SetupGet(value => value.HttpContext).Returns(() => reader.User is null ? null : new DefaultHttpContext { User = reader.User });
            services.AddSingleton(accessor.Object);
            services.AddSingleton(new Mock<IContentDefinitionManager>().Object);
            var manager = new Mock<IServiceLevelPolicyManager>();
            manager.Setup(value => value.ListByScopeAsync(TicketsConstants.ServiceLevelScope, It.IsAny<CancellationToken>())).ReturnsAsync(policies);
            services.AddSingleton(manager.Object);
            new ReportsStartup().ConfigureServices(services);
        });

    private static async Task<ReportDocument> RunAsync<TReport>(CalendarTestHarness harness, ReportFilter filter = null, params object[] dependencies)
        where TReport : class, IReport
    {
        await using var scope = harness.CreateScope();
        var report = ActivatorUtilities.CreateInstance<TReport>(scope.ServiceProvider, dependencies);

        return await report.RunAsync(new ReportContext(filter ?? new ReportFilter()), TestContext.Current.CancellationToken);
    }

    private static Dictionary<string, string> Metrics(ReportDocument document)
        => document.Sections.SelectMany(section => section.Metrics).ToDictionary(metric => metric.Label, metric => metric.Value, StringComparer.Ordinal);

    private sealed class ReaderHolder
    {
        public ClaimsPrincipal User { get; set; }
    }
}
