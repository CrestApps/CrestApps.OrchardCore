using CrestApps.OrchardCore.Memberships;
using CrestApps.OrchardCore.Memberships.Indexes;
using CrestApps.OrchardCore.Memberships.Migrations;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Memberships.Services;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Services;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Memberships;

/// <summary>
/// Memberships moved from the Memberships module to Memberships.Abstractions with their namespace kept. The data layer
/// stores each document's type with its assembly, so until the migration points them at the new assembly, the
/// memberships saved before the move are not found. These tests build the version 1 schema, store a membership the way
/// the module did, and run the update on a real SQLite store inside a transaction that already holds a write, as the
/// host runs it.
/// </summary>
public sealed class MembershipTypeMoveMigrationTests : IAsyncLifetime
{
    private static readonly DateTime _start = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"membership-type-move-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // No index providers: version 1 had only the memberships index, which this store doesn't write.
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(MembershipsConstants.CollectionName, cancellationToken);
        await _store.InitializeCollectionAsync(MembershipsConstants.VisitsCollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            // Version 1 of the memberships index.
            await schemaBuilder.CreateMapIndexTableAsync<MembershipIndex>(table => table
                .Column<string>("ItemId", column => column.WithLength(26))
                .Column<string>("UserId", column => column.WithLength(26))
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("UserName", column => column.Nullable().WithLength(255))
                .Column<int>("Status")
                .Column<DateTime>("EndsUtc", column => column.Nullable())
                .Column<DateTime>("CreatedUtc"),
                collection: MembershipsConstants.CollectionName);

            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(new Membership { ItemId = "gold-1", UserId = "ann", UserName = "ann", ContentItemId = "gold", Status = MembershipStatus.Active, StartsUtc = _start, CreatedUtc = _start }, false, MembershipsConstants.CollectionName, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        // Store it as the module did before the move: the same type name, in the module's assembly.
        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);
            var type = schemaBuilder.Dialect.QuoteForColumnName("Type");

            await using var command = transaction.Connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"UPDATE {DocumentTable(schemaBuilder)} SET {type} = '{typeof(Membership).FullName}, {MembershipMigrations.LegacyAssemblyName}' WHERE {type} = '{typeof(Membership).FullName}, {typeof(Membership).Assembly.GetName().Name}'";

            Assert.Equal(1, await command.ExecuteNonQueryAsync(cancellationToken));

            await transaction.CommitAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task BeforeTheMigration_AMembershipStoredFromTheModuleIsNotFound()
        => Assert.Equal(0, await CountAsync());

    [Fact]
    public async Task UpdateFrom1_PointsMembershipsAtTheAbstractionsAssembly_AndAddsThePeopleAndVisitsIndexes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            // The host runs a feature's steps on one transaction that has already written, which holds SQLite's only
            // write lock: a step that opened a connection of its own would wait on it.
            await schemaBuilder.CreateTableAsync("MembershipTypeMoveProbe", table => table.Column<int>("Id"));

            var version = await new MembershipMigrations(Mock.Of<IContentDefinitionManager>(), _store) { SchemaBuilder = schemaBuilder }.UpdateFrom1Async();

            await transaction.CommitAsync(cancellationToken);

            Assert.Equal(2, version);
        }

        Assert.Equal(1, await CountAsync());

        // A store with every index reads the new columns and tables.
        var path = _databasePath;
        var updated = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));
        updated.RegisterIndexes([new MembershipIndexProvider(), new MembershipPersonIndexProvider()], MembershipsConstants.CollectionName);
        updated.RegisterIndexes([new MembershipVisitIndexProvider()], MembershipsConstants.VisitsCollectionName);

        try
        {
            await using var session = updated.CreateSession();

            Assert.Empty(await new MembershipStore(session).ListRenewalDueAsync(_start.AddYears(1), 10, cancellationToken));
            Assert.Null(await new MembershipStore(session).FindByCardAsync("AAAAABBBBB", cancellationToken));
            Assert.Empty(await new MembershipVisitStore(session).ListByMembershipAsync("gold-1", 10, cancellationToken));
        }
        finally
        {
            updated.Dispose();
        }
    }

    private async Task<int> CountAsync()
    {
        await using var session = _store.CreateSession();

        // A query on the document type alone, with no index, matches the stored type name exactly.
        return await session.Query<Membership>(collection: MembershipsConstants.CollectionName).CountAsync(TestContext.Current.CancellationToken);
    }

    private string DocumentTable(SchemaBuilder schemaBuilder)
        => schemaBuilder.Dialect.QuoteForTableName(
            schemaBuilder.TablePrefix + schemaBuilder.TableNameConvention.GetDocumentTable(MembershipsConstants.CollectionName),
            _store.Configuration.Schema);
}
