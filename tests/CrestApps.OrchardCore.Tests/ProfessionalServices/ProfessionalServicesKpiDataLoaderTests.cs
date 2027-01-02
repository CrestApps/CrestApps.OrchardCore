using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The KPI loader reads each data set once (a load run found the time entries, the largest data set, read twice per KPI
/// page), says what it leaves out, and takes what a block computes itself as the block gives it.
/// </summary>
public sealed class ProfessionalServicesKpiDataLoaderTests
{
    private static readonly KpiPeriod _november = new(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));

    [Fact]
    public async Task LoadAsync_ReadsEachDataSetOnce()
    {
        // Arrange: every data source is on and empty; the reads are counted by data set.
        var dataSource = new CountingDataSource();
        var loader = new ProfessionalServicesKpiDataLoader(
            new SingleDataSourceManager(dataSource),
            NullLogger<ProfessionalServicesKpiDataLoader>.Instance);

        // Act
        await loader.LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), new KpiPeriod(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), TimeZoneInfo.Utc, "USD", new KpiLoadOptions(_november, Projects: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("TimeEntries", dataSource.Reads);
        Assert.Empty(dataSource.Reads.GroupBy(dataSet => dataSet, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => $"{group.Key} read {group.Count()} times"));
    }

    [Fact]
    public async Task LoadAsync_ADataSetThatFailsOrIsCutOff_IsRecordedAsAnIssue()
    {
        // Arrange: the tickets can't be read, and the time entries have more rows than are read.
        var dataSource = new CountingDataSource();
        dataSource.Failing.Add("Tickets");
        dataSource.Huge.Add("TimeEntries");
        var loader = new ProfessionalServicesKpiDataLoader(
            new SingleDataSourceManager(dataSource),
            NullLogger<ProfessionalServicesKpiDataLoader>.Instance);

        // Act
        var data = await loader.LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), new KpiPeriod(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), TimeZoneInfo.Utc, "USD", options: null, TestContext.Current.CancellationToken);

        // Assert: the report can say what its figures leave out, rather than show figures that look complete.
        Assert.Contains(data.Issues, issue => issue.DataSet == "Tickets" && issue.Kind == KpiDataIssueKind.Unreadable);
        Assert.Contains(data.Issues, issue => issue.DataSet == "TimeEntries" && issue.Kind == KpiDataIssueKind.Truncated);
        Assert.Equal(2, data.Issues.Count);
    }

    [Fact]
    public async Task LoadAsync_ReadsCapacityForThePeriod_InReadsOfAtMost92Days()
    {
        // Arrange: a year; without a Date condition the capacity data set gives the four weeks from today.
        var dataSource = new CountingDataSource();
        var services = new ServiceCollection().AddSingleton(Mock.Of<IStaffMemberManager>()).BuildServiceProvider();
        var loader = new ProfessionalServicesKpiDataLoader(
            new SingleDataSourceManager(dataSource),
            NullLogger<ProfessionalServicesKpiDataLoader>.Instance,
            stages: services.GetService<ITimeStageManager>(),
            categories: services.GetService<ITimeCategoryManager>(),
            staffMembers: services.GetService<IStaffMemberManager>(),
            rates: services.GetService<IRateResolver>(),
            exchangeRates: services.GetService<IExchangeRateService>(),
            profitability: services.GetService<AgreementProfitabilityService>(),
            authorizationService: services.GetService<IAuthorizationService>());

        // Act
        await loader.LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), new KpiPeriod(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), TimeZoneInfo.Utc, "USD", options: null, TestContext.Current.CancellationToken);

        // Assert: the reads cover every day of the year once.
        var ranges = dataSource.Queries
            .Where(query => query.DataSet == "CapacityDays")
            .Select(query => Assert.Single(query.Conditions, condition => condition.Field == "Date" && condition.Operator == DataFilterOperator.Between))
            .Select(condition => (From: DateOnly.FromDateTime((DateTime)condition.Values[0]), To: DateOnly.FromDateTime((DateTime)condition.Values[1])))
            .ToList();

        Assert.Equal(new DateOnly(2026, 1, 1), ranges[0].From);
        Assert.Equal(new DateOnly(2026, 12, 31), ranges[^1].To);
        Assert.All(ranges, range => Assert.InRange(range.To.DayNumber - range.From.DayNumber + 1, 1, 92));
        Assert.All(ranges.Skip(1).Zip(ranges), pair => Assert.Equal(pair.Second.To.AddDays(1), pair.First.From));
    }

    [Fact]
    public async Task LoadAsync_TakesMetAndBreachedFromServiceLevels()
    {
        // Arrange: a response met, a resolution that ended breached, one still running that is breached, and the timer
        // of a work order.
        var solved = new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);
        var dataSource = new CountingDataSource();
        dataSource.Tables["ServiceLevelTimers"] = (["SubjectKind", "SubjectId", "Metric", "Met", "Breached", "ElapsedMinutes", "EndedUtc"],
        [
            ["Ticket", "t1", "FirstResponse", true, false, 12.5m, solved],
            ["Ticket", "t1", "Resolution", false, true, 60m, solved],
            ["Ticket", "t2", "Resolution", false, true, null, null],
            ["WorkOrder", "t1", "Resolution", true, false, 5m, solved],
        ]);
        dataSource.Tables["Tickets"] = (["TicketId", "Priority", "CreatedUtc", "StatusCategory"],
        [
            ["t1", "High", solved.AddHours(-1), "Solved"],
            ["t2", "High", solved.AddHours(-1), "Open"],
        ]);

        // Act
        var data = await LoadAsync(dataSource, new ServiceCollection().BuildServiceProvider(), options: null);
        var calculator = new ProfessionalServicesKpiCalculator(data, TimeZoneInfo.Utc);

        // Assert: only timers that ended count toward attainment.
        var condition = Assert.Single(dataSource.Queries.Single(query => query.DataSet == "ServiceLevelTimers").Conditions);
        Assert.Equal(("SubjectKind", "Ticket"), (condition.Field, condition.Values[0]?.ToString()));
        Assert.Equal([("FirstResponse", 1, 1), ("Resolution", 1, 0)], calculator.SlaAttainment(_november).Select(row => (row.Metric, row.Completed, row.Met)));
        Assert.Equal(750L, calculator.Times(_november, "FirstResponse").MedianSeconds);
        Assert.Equal(["t1", "t2"], data.Tickets.Where(ticket => ticket.Timers.Any(timer => timer.Breached)).Select(ticket => ticket.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadAsync_ReadsTheAgreementsOwnProfitability_WithThePermission(bool permitted)
    {
        // Arrange: a euro agreement earning 1,000 for 10 hours at 40, one that started later and one that ended before;
        // a euro is 1.10 dollars.
        var dataSource = new CountingDataSource();
        dataSource.Tables["AgreementRegister"] = (["AgreementId", "StartDate", "EndDate", "Status"],
        [
            ["agr", new DateTime(2026, 1, 1), null, "Active"],
            ["later", new DateTime(2026, 12, 1), null, "Active"],
            ["over", new DateTime(2025, 1, 1), new DateTime(2025, 12, 31), "Expired"],
        ]);
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => new Agreement { ItemId = id, Currency = "EUR" });
        var source = new Mock<IAgreementProfitabilitySource>();
        source.Setup(value => value.ContributeAsync(It.IsAny<Agreement>(), It.IsAny<AgreementProfitabilityInput>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementProfitabilityInput input, CancellationToken _) =>
            {
                input.Revenue.Add(new ProfitabilityRevenue("Addition", input.PeriodStart, 1000m, "EUR", Billed: true));
                input.Time.Add(new ProfitabilityTime(input.PeriodStart, 600, 40m, "EUR"));
            })
            .Returns(Task.CompletedTask);
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(service => service.GetRateAsync("EUR", "USD", It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, DateOnly day, CancellationToken _) => new ExchangeRateQuote(1.10m, day, "Test"));
        await using var services = new ServiceCollection()
            .AddSingleton(new AgreementProfitabilityService(agreements.Object, [source.Object]))
            .AddSingleton(rates.Object)
            .AddSingleton(permitted ? TestSecurity.Granting(AgreementsPermissions.ViewAgreementFinancials) : TestSecurity.Granting())
            .BuildServiceProvider();

        // Act
        var data = await LoadAsync(dataSource, services, new KpiLoadOptions(_november));
        var without = await LoadAsync(dataSource, services, options: null);

        // Assert
        Assert.Empty(without.AgreementEconomics);

        if (permitted)
        {
            Assert.Equal(new AgreementEconomics("agr", 1100m, 600, 110m, 440m, 0m, 0m, 660m, 60m), Assert.Single(data.AgreementEconomics));
            Assert.Empty(data.Issues);
        }
        else
        {
            Assert.Empty(data.AgreementEconomics);
            Assert.Equal(KpiDataIssueKind.NotPermitted, Assert.Single(data.Issues).Kind);
        }
    }

    [Fact]
    public async Task LoadAsync_AnAgreementWithNoRateForACost_IsLeftOutAndSaid()
    {
        // Arrange
        var dataSource = new CountingDataSource();
        dataSource.Tables["AgreementRegister"] = (["AgreementId", "StartDate", "Status"], [["agr", new DateTime(2026, 1, 1), "Active"]]);
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("agr", It.IsAny<CancellationToken>())).ReturnsAsync(new Agreement { ItemId = "agr", Currency = "USD" });
        var source = new Mock<IAgreementProfitabilitySource>();
        source.Setup(value => value.ContributeAsync(It.IsAny<Agreement>(), It.IsAny<AgreementProfitabilityInput>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementProfitabilityInput input, CancellationToken _) => input.Expenses.Add(new ProfitabilityExpense(input.PeriodStart, 10m, "GBP")))
            .Returns(Task.CompletedTask);
        await using var services = new ServiceCollection()
            .AddSingleton(new AgreementProfitabilityService(agreements.Object, [source.Object]))
            .AddSingleton(TestSecurity.Granting(AgreementsPermissions.ViewAgreementFinancials))
            .BuildServiceProvider();

        // Act
        var data = await LoadAsync(dataSource, services, new KpiLoadOptions(_november));

        // Assert
        Assert.Empty(data.AgreementEconomics);
        var issue = Assert.Single(data.Issues);
        Assert.Equal((KpiDataIssueKind.NoProfitability, 1), (issue.Kind, issue.Count));
    }

    [Fact]
    public async Task LoadAsync_TakesTheProjectsOwnActualCostAndForecast()
    {
        // Arrange
        var dataSource = new CountingDataSource();
        dataSource.Tables["ProjectBudgets"] = (["ProjectId", "Currency", "PlannedAmount", "ActualAmount", "ForecastAmount"], [["p", "USD", 1000m, 250m, 1050m]]);
        dataSource.Tables["Projects"] = (["ProjectId", "Number", "Name"], [["p", "PRJ-1", "Migration"]]);

        // Act
        var data = await LoadAsync(dataSource, new ServiceCollection().BuildServiceProvider(), new KpiLoadOptions(Projects: true));
        var result = new ProfessionalServicesKpiCalculator(data, TimeZoneInfo.Utc).ProjectEconomics("p", _november.End);

        // Assert
        Assert.Equal((1000m, 250m, 1050m), (result.BudgetAtCompletion, result.ActualCost, result.EstimateAtCompletion.Value));
        Assert.Equal("PRJ-1 Migration", Assert.Single(data.Projects).Name);
    }

    private static Task<ProfessionalServicesKpiData> LoadAsync(CountingDataSource dataSource, IServiceProvider services, KpiLoadOptions options)
        => new ProfessionalServicesKpiDataLoader(
            new SingleDataSourceManager(dataSource),
            NullLogger<ProfessionalServicesKpiDataLoader>.Instance,
            stages: services.GetService<ITimeStageManager>(),
            categories: services.GetService<ITimeCategoryManager>(),
            staffMembers: services.GetService<IStaffMemberManager>(),
            rates: services.GetService<IRateResolver>(),
            exchangeRates: services.GetService<IExchangeRateService>(),
            profitability: services.GetService<AgreementProfitabilityService>(),
            authorizationService: services.GetService<IAuthorizationService>())
            .LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), _november, TimeZoneInfo.Utc, "USD", options, TestContext.Current.CancellationToken);

    private sealed class CountingDataSource : IDataSource
    {
        public static string Name => "Counting";

        public static LocalizationSource DisplayName => LocalizationSource.Create("Counting");

        public static LocalizationSource Description => LocalizationSource.Create("Counts the reads.");

        public List<string> Reads { get; } = [];

        public List<DataSourceQuery> Queries { get; } = [];

        public HashSet<string> Failing { get; } = [];

        public HashSet<string> Huge { get; } = [];

        /// <summary>
        /// Gets the fields and rows of the data sets that aren't empty.
        /// </summary>
        public Dictionary<string, (string[] Fields, object[][] Rows)> Tables { get; } = new(StringComparer.Ordinal);

        public Task<IReadOnlyList<DataSetDescriptor>> GetDataSetsAsync(DataSourceContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<DataSetDescriptor>>([]);

        public Task<DataSetSchema> GetSchemaAsync(string dataSet, DataSourceContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<DataSetSchema>(null);

        public IAsyncEnumerable<DataBatch> ReadAsync(DataSourceQuery query, CancellationToken cancellationToken = default)
        {
            Reads.Add(query.DataSet);
            Queries.Add(query);

            if (Failing.Contains(query.DataSet))
            {
                throw new InvalidOperationException("The store is down.");
            }

            return Huge.Contains(query.DataSet)
                ? Many(query.MaxRows)
                : Tables.TryGetValue(query.DataSet, out var table) ? Rows(table.Fields, table.Rows) : Empty();
        }

        private static async IAsyncEnumerable<DataBatch> Rows(string[] fields, object[][] rows)
        {
            await Task.CompletedTask;

            yield return new DataBatch([.. fields.Select(field => new DataField(field, field, DataFieldType.Text))], [.. rows]);
        }

        private static async IAsyncEnumerable<DataBatch> Table(string[] fields, object[][] rows)
        {
            await Task.CompletedTask;

            yield return new DataBatch([.. fields.Select(field => new DataField(field, field, DataFieldType.Text))], rows);
        }

        private static async IAsyncEnumerable<DataBatch> Empty()
        {
            await Task.CompletedTask;

            yield break;
        }

        // As many rows as asked for: one more than the reader keeps, so it is cut off.
        private static async IAsyncEnumerable<DataBatch> Many(int count)
        {
            await Task.CompletedTask;

            var row = Array.Empty<object>();

            yield return new DataBatch([], [.. Enumerable.Repeat(row, count)]);
        }
    }

    private sealed class SingleDataSourceManager : IDataSourceManager
    {
        private readonly CountingDataSource _dataSource;

        public SingleDataSourceManager(CountingDataSource dataSource)
        {
            _dataSource = dataSource;
        }

        public IReadOnlyList<DataSourceDescriptor> GetDataSources() => [DataSourceDescriptor.Create<CountingDataSource>()];

        public DataSourceDescriptor GetDescriptor(string name) => DataSourceDescriptor.Create<CountingDataSource>();

        public IDataSource GetDataSource(string name) => _dataSource;
    }
}
