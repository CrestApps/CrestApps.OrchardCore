using System.Security.Claims;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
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

    private sealed class CountingDataSource : IDataSource
    {
        public static string Name => "Counting";

        public static LocalizationSource DisplayName => LocalizationSource.Create("Counting");

        public static LocalizationSource Description => LocalizationSource.Create("Counts the reads.");

        public List<string> Reads { get; } = [];

        public Task<IReadOnlyList<DataSetDescriptor>> GetDataSetsAsync(DataSourceContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<DataSetDescriptor>>([]);

        public Task<DataSetSchema> GetSchemaAsync(string dataSet, DataSourceContext context, CancellationToken cancellationToken = default)
            => Task.FromResult<DataSetSchema>(null);

        public IAsyncEnumerable<DataBatch> ReadAsync(DataSourceQuery query, CancellationToken cancellationToken = default)
        {
            Reads.Add(query.DataSet);

            return Empty();
        }

        private static async IAsyncEnumerable<DataBatch> Empty()
        {
            await Task.CompletedTask;

            yield break;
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
