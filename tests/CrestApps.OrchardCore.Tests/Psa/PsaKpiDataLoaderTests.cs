using System.Security.Claims;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Psa;

/// <summary>
/// The KPI loader reads each data set once (WP16-T04). The load run found the time entries, the largest data set, read
/// twice per KPI page: once for the entries and again for the work roles of people.
/// </summary>
public sealed class PsaKpiDataLoaderTests
{
    [Fact]
    public async Task LoadAsync_ReadsEachDataSetOnce()
    {
        // Arrange: every data source is on and empty; the reads are counted by data set.
        var dataSource = new CountingDataSource();
        var loader = new PsaKpiDataLoader(new SingleDataSourceManager(dataSource), new ServiceCollection().BuildServiceProvider(), NullLogger<PsaKpiDataLoader>.Instance);

        // Act
        await loader.LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), new KpiPeriod(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), TimeZoneInfo.Utc, "USD", TestContext.Current.CancellationToken);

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
        var loader = new PsaKpiDataLoader(new SingleDataSourceManager(dataSource), new ServiceCollection().BuildServiceProvider(), NullLogger<PsaKpiDataLoader>.Instance);

        // Act
        var data = await loader.LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), new KpiPeriod(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), TimeZoneInfo.Utc, "USD", TestContext.Current.CancellationToken);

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
        var loader = new PsaKpiDataLoader(new SingleDataSourceManager(dataSource), services, NullLogger<PsaKpiDataLoader>.Instance);

        // Act
        await loader.LoadAsync(new ClaimsPrincipal(new ClaimsIdentity("Test")), new KpiPeriod(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), TimeZoneInfo.Utc, "USD", TestContext.Current.CancellationToken);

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

    private sealed class CountingDataSource : IDataSource
    {
        public static string Name => "Counting";

        public static LocalizationSource DisplayName => LocalizationSource.Create("Counting");

        public static LocalizationSource Description => LocalizationSource.Create("Counts the reads.");

        public List<string> Reads { get; } = [];

        public List<DataSourceQuery> Queries { get; } = [];

        public HashSet<string> Failing { get; } = [];

        public HashSet<string> Huge { get; } = [];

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

            return Huge.Contains(query.DataSet) ? Many(query.MaxRows) : Empty();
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
