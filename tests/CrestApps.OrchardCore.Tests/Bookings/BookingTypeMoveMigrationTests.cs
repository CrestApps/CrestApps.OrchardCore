using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Indexes;
using CrestApps.OrchardCore.Bookings.Migrations;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Services;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// Bookings, dates and balances moved from the Bookings module to Bookings.Abstractions with their namespaces kept. The
/// data layer stores each document's type with its assembly, so a query on the document type finds none of the
/// documents saved before the move, and their stored type no longer resolves, until the migration points them at the
/// new assembly. These tests store documents the way the module stored them
/// and run the migration step on a real SQLite store, inside a transaction that already holds a write, as the host
/// runs it.
/// </summary>
public sealed class BookingTypeMoveMigrationTests : IAsyncLifetime
{
    private static readonly DateTime _start = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"booking-type-move-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new BookingSlotIndexProvider(), new BookingIndexProvider(), new BookingBalanceIndexProvider()], BookingsConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(BookingsConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);

            // A new site saves its documents with the new assembly already, so Create is at the last version.
            Assert.Equal(4, await Migrations(new SchemaBuilder(_store.Configuration, transaction)).CreateAsync());

            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(new BookingSlot { ItemId = "slot-1", ContentItemId = "product-tour", SlotKey = "2026-09-01", StartsUtc = _start, Capacity = 10 }, false, BookingsConstants.CollectionName, cancellationToken);
            await session.SaveAsync(new Booking { ItemId = "booking-1", OrderId = "order-1", ContentItemId = "product-tour", SlotKeys = ["2026-09-01"], StartsUtc = _start, Status = BookingStatus.Confirmed, CreatedUtc = _start }, false, BookingsConstants.CollectionName, cancellationToken);
            await session.SaveAsync(new BookingBalance { ItemId = "balance-1", OrderId = "order-1", Amount = 50m, Currency = "USD", DueUtc = _start, Status = BookingBalanceStatus.Scheduled, CreatedUtc = _start }, false, BookingsConstants.CollectionName, cancellationToken);

            await session.SaveChangesAsync(cancellationToken);
        }

        // Store them as the module did before the move: the same type names, in the module's assembly.
        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            foreach (var type in new[] { typeof(Booking), typeof(BookingSlot), typeof(BookingBalance) })
            {
                await using var command = transaction.Connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"UPDATE {DocumentTable(schemaBuilder)} SET {schemaBuilder.Dialect.QuoteForColumnName("Type")} = '{type.FullName}, {BookingMigrations.LegacyAssemblyName}' WHERE {schemaBuilder.Dialect.QuoteForColumnName("Type")} = '{type.FullName}, {type.Assembly.GetName().Name}'";

                Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellationToken));
            }

            await transaction.CommitAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task BeforeTheMigration_DocumentsStoredFromTheModuleAreNotFound()
    {
        // Act
        var (bookings, slots, balances) = await CountAsync();

        // Assert
        Assert.Equal(0, bookings);
        Assert.Equal(0, slots);
        Assert.Equal(0, balances);
    }

    [Fact]
    public async Task UpdateFrom3_PointsBookingsDatesAndBalancesAtTheAbstractionsAssembly()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            // The host runs a feature's steps on one transaction that has already written, which holds SQLite's only
            // write lock: a step that opened a connection of its own would wait on it.
            await schemaBuilder.CreateTableAsync("BookingTypeMoveProbe", table => table.Column<int>("Id"));

            // Act
            var version = await Migrations(schemaBuilder).UpdateFrom3Async();
            var again = await Migrations(schemaBuilder).UpdateFrom3Async();

            await transaction.CommitAsync(cancellationToken);

            // Assert
            Assert.Equal(4, version);
            Assert.Equal(4, again);
        }

        var (bookings, slots, balances) = await CountAsync();

        Assert.Equal(1, bookings);
        Assert.Equal(1, slots);
        Assert.Equal(1, balances);

        await using var reader = _store.CreateSession();
        var booking = await reader.Query<Booking, BookingIndex>(index => index.ItemId == "booking-1", collection: BookingsConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);

        Assert.NotNull(booking);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal("product-tour", booking.ContentItemId);
    }

    private async Task<(int Bookings, int Slots, int Balances)> CountAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var session = _store.CreateSession();

        // A query on the document type alone, with no index, matches the stored type name exactly.
        var bookings = await session.Query<Booking>(collection: BookingsConstants.CollectionName).CountAsync(cancellationToken);
        var slots = await session.Query<BookingSlot>(collection: BookingsConstants.CollectionName).CountAsync(cancellationToken);
        var balances = await session.Query<BookingBalance>(collection: BookingsConstants.CollectionName).CountAsync(cancellationToken);

        return (bookings, slots, balances);
    }

    private string DocumentTable(SchemaBuilder schemaBuilder)
        => schemaBuilder.Dialect.QuoteForTableName(
            schemaBuilder.TablePrefix + schemaBuilder.TableNameConvention.GetDocumentTable(BookingsConstants.CollectionName),
            _store.Configuration.Schema);

    private BookingMigrations Migrations(ISchemaBuilder schemaBuilder)
        => new(Mock.Of<IContentDefinitionManager>(), _store)
        {
            SchemaBuilder = schemaBuilder,
        };
}
