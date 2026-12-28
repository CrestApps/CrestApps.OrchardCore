using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Reports;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Omnichannel;

/// <summary>
/// The pipeline report reads the amounts of the deals from their index rows, on a real SQLite store.
/// </summary>
public sealed class OpportunityPipelineReportSqliteTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-pipeline-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        new ServiceCollection().AddIndexNumberReading();

        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new DealIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await new SchemaBuilder(_store.Configuration, transaction).CreateMapIndexTableAsync<OpportunityIndex>(table => table
            .Column<string>("ContentItemId")
            .Column<string>("ContentType")
            .Column<bool>("Published")
            .Column<bool>("Latest")
            .Column<string>("StageId")
            .Column<bool>("IsClosed")
            .Column<bool>("IsWon")
            .Column<int>("Probability", column => column.Nullable())
            .Column<decimal>("Amount", column => column.Nullable())
            .Column<int>("ForecastCategory", column => column.WithDefault(0))
            .Column<DateTime>("CloseDate", column => column.Nullable())
            .Column<string>("OwnerId")
            .Column<string>("AccountContentItemId")
            .Column<string>("CampaignId")
            .Column<string>("PrimaryContactItemId")
            .Column<string>("SourceId")
            .Column<string>("ConvertedFromLeadItemId")
            .Column<DateTime>("CreatedUtc", column => column.Nullable())
            .Column<int>("ForecastCategory")
            .Column<decimal>("OneTimeAmount", column => column.Nullable())
            .Column<decimal>("RecurringAmount", column => column.Nullable()));
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("224.68", "995", null)]
    [InlineData("995", "224.68", null)]
    [InlineData(null, "995", "224.68")]
    public async Task TheReport_AddsUpWholeAmountsAndAmountsWithCents(params string[] amounts)
    {
        // Arrange
        await using (var session = _store.CreateSession())
        {
            foreach (var amount in amounts)
            {
                await session.SaveAsync(
                    new Deal { Amount = amount is null ? null : decimal.Parse(amount, CultureInfo.InvariantCulture) },
                    cancellationToken: TestContext.Current.CancellationToken);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var stages = new Mock<INamedCatalog<OpportunityStage>>();
        stages.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        await using var reading = _store.CreateSession();
        var report = new OpportunityPipelineReportProvider(reading, stages.Object, new PassThroughStringLocalizer<OpportunityPipelineReportProvider>());

        // Act
        var document = await report.RunAsync(new ReportContext(new ReportFilter()), TestContext.Current.CancellationToken);

        // Assert
        var total = document.Sections[0].Rows[^1].Cells;
        Assert.Equal("Open pipeline", total[0]);
        Assert.Equal("3", total[1]);
        Assert.Equal(1219.68m.ToString("N2", CultureInfo.CurrentCulture), total[2]);
    }

    public sealed class Deal
    {
        public decimal? Amount { get; set; }
    }

    private sealed class DealIndexProvider : IndexProvider<Deal>
    {
        public override void Describe(DescribeContext<Deal> context)
            => context.For<OpportunityIndex>().Map(deal => new OpportunityIndex { Latest = true, Amount = deal.Amount });
    }
}
