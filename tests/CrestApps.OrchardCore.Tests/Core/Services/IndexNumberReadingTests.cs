using System.Data;
using System.Globalization;
using CrestApps.OrchardCore.Tests.Utilities;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Core.Services;

/// <summary>
/// SQLite keeps the whole amounts of a decimal column as integers and the others as floating-point numbers, and a query
/// over index rows of both kinds has to read them all.
/// </summary>
public sealed class IndexNumberReadingTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-index-numbers-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        new ServiceCollection().AddIndexNumberReading();

        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new MeasurementIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await new SchemaBuilder(_store.Configuration, transaction).CreateMapIndexTableAsync<MeasurementIndex>(table => table
            .Column<decimal>("Amount")
            .Column<decimal>("Percent", column => column.Nullable())
            .Column<double>("Latitude")
            .Column<double>("Longitude", column => column.Nullable()));
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    public static TheoryData<string[]> Amounts => new()
    {
        new[] { "224.68", "995.00" },
        new[] { "995.00", "224.68" },
        new[] { "0", "-0.01", "1234567.89", "-12" },
    };

    [Theory]
    [MemberData(nameof(Amounts))]
    public async Task ADecimalColumn_IsRead_WhicheverKindOfNumberComesFirst(string[] amounts)
    {
        // Arrange
        var expected = amounts.Select(amount => decimal.Parse(amount, CultureInfo.InvariantCulture)).ToArray();
        await SaveAsync(expected.Select(amount => new Measurement { Amount = amount }));

        // The column does mix both kinds; without that the test would prove nothing.
        Assert.Equal(["integer", "real"], await GetStoredKindsAsync("Amount"));

        // Act
        var rows = await ReadAsync();

        // Assert
        Assert.Equal(expected, rows.Select(row => row.Amount));
    }

    [Theory]
    [InlineData("66.67", "100", null)]
    [InlineData("100", null, "66.67")]
    [InlineData(null, "66.67", "100")]
    [InlineData(null, "100", "66.67")]
    public async Task ADecimalColumnThatCanBeEmpty_IsRead_WhicheverKindOfNumberComesFirst(params string[] percents)
    {
        // Arrange
        decimal?[] expected = [.. percents.Select(percent => percent is null ? (decimal?)null : decimal.Parse(percent, CultureInfo.InvariantCulture))];
        await SaveAsync(expected.Select(percent => new Measurement { Percent = percent }));
        Assert.Equal(["integer", "null", "real"], await GetStoredKindsAsync("Percent"));

        // Act
        var rows = await ReadAsync();

        // Assert
        Assert.Equal(expected, rows.Select(row => row.Percent));
    }

    [Fact]
    public async Task ADoubleColumn_IsRead_WithWholeAndOtherNumbers()
    {
        // Arrange
        await SaveAsync(
        [
            new Measurement { Latitude = 36.17, Longitude = null },
            new Measurement { Latitude = 36, Longitude = -115 },
            new Measurement { Latitude = 0, Longitude = -115.14 },
        ]);

        // SQLite turns every value of a double column into a floating-point number, so these columns don't mix.
        Assert.Equal(["real"], await GetStoredKindsAsync("Latitude"));

        // Act
        var rows = await ReadAsync();

        // Assert
        Assert.Equal([36.17, 36d, 0d], rows.Select(row => row.Latitude));
        Assert.Equal([null, -115d, -115.14], rows.Select(row => row.Longitude));
    }

    [Fact]
    public void NumbersOfTheOtherDatabases_AreReadAsTheyAre()
    {
        // Arrange: their readers hand out a decimal for a decimal column, and a double or a float for the others.
        using var table = new DataTable();
        table.Columns.Add("Amount", typeof(decimal));
        table.Columns.Add("Percent", typeof(decimal));
        table.Columns.Add("Latitude", typeof(double));
        table.Columns.Add("Longitude", typeof(float));
        table.Rows.Add(12345678901234.5678m, 0.10m, 36.170000000000002, -115.5f);
        table.Rows.Add(decimal.MaxValue, DBNull.Value, double.MaxValue, DBNull.Value);
        using var reader = table.CreateDataReader();

        // Act
        var rows = reader.Parse<MeasurementIndex>().ToList();

        // Assert
        Assert.Equal([12345678901234.5678m, decimal.MaxValue], rows.Select(row => row.Amount));
        Assert.Equal([0.10m, null], rows.Select(row => row.Percent));
        Assert.Equal("0.10", rows[0].Percent.Value.ToString(CultureInfo.InvariantCulture));
        Assert.Equal([36.170000000000002, double.MaxValue], rows.Select(row => row.Latitude));
        Assert.Equal([-115.5, null], rows.Select(row => row.Longitude));
    }

    [Theory]
    [InlineData(typeof(decimal), DbType.Decimal)]
    [InlineData(typeof(decimal?), DbType.Decimal)]
    [InlineData(typeof(double), DbType.Double)]
    [InlineData(typeof(float?), DbType.Single)]
    public void Parameters_AreStillWrittenByDapperItself(Type type, DbType expected)
    {
        // Act
#pragma warning disable CS0618 // The only way to ask Dapper whether a reader of ours would write a parameter.
        var dbType = SqlMapper.LookupDbType(type, "value", demand: true, out var handler);
#pragma warning restore CS0618

        // Assert
        Assert.Equal(expected, dbType);
        Assert.Null(handler);
    }

    private async Task SaveAsync(IEnumerable<Measurement> measurements)
    {
        await using var session = _store.CreateSession();

        foreach (var measurement in measurements)
        {
            await session.SaveAsync(measurement, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<MeasurementIndex>> ReadAsync()
    {
        await using var session = _store.CreateSession();

        return await session.QueryIndex<MeasurementIndex>().OrderBy(index => index.Id).ListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IEnumerable<string>> GetStoredKindsAsync(string column)
    {
        await using var connection = _store.Configuration.ConnectionFactory.CreateConnection();

        return await connection.QueryAsync<string>($"SELECT DISTINCT typeof({column}) FROM MeasurementIndex ORDER BY 1");
    }

    public sealed class Measurement
    {
        public decimal Amount { get; set; }

        public decimal? Percent { get; set; }

        public double Latitude { get; set; }

        public double? Longitude { get; set; }
    }

    public sealed class MeasurementIndex : MapIndex
    {
        public decimal Amount { get; set; }

        public decimal? Percent { get; set; }

        public double Latitude { get; set; }

        public double? Longitude { get; set; }
    }

    private sealed class MeasurementIndexProvider : IndexProvider<Measurement>
    {
        public override void Describe(DescribeContext<Measurement> context)
            => context.For<MeasurementIndex>().Map(measurement => new MeasurementIndex
            {
                Amount = measurement.Amount,
                Percent = measurement.Percent,
                Latitude = measurement.Latitude,
                Longitude = measurement.Longitude,
            });
    }
}
