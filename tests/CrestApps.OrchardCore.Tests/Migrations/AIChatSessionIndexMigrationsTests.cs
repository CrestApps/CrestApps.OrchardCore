using CrestApps.Core.AI.Models;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes.AIChat;
using CrestApps.OrchardCore.AI.Migrations;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Migrations;

/// <summary>
/// Covers the upgrade step that adds the <c>ClientId</c> column to an AI chat session index table created before the
/// column existed.
/// </summary>
/// <remarks>
/// Such a table makes every chat query fail with "Invalid column name 'ClientId'". The step must add the column, and it
/// must not fail when the column was already added by hand, because a failed step cancels the migrations after it.
/// </remarks>
public sealed class AIChatSessionIndexMigrationsTests
{
    private const string TablePrefix = "tenant_";
    private const string ClientIdIndexName = "IDX_AIChatSession_ClientId";

    private static readonly YesSqlStoreOptions _options = new();

    [Fact]
    public async Task UpdateFrom5Async_WhenTheColumnIsMissing_AddsTheColumnAndItsIndex()
    {
        var databasePath = DatabasePath();
        var store = await CreateStoreAsync(databasePath);

        try
        {
            await using var session = store.CreateSession();
            var schemaBuilder = new SchemaBuilder(store.Configuration, await session.BeginTransactionAsync(TestContext.Current.CancellationToken));
            await CreateTableWithoutClientIdAsync(schemaBuilder);

            var logger = new CapturingLogger();
            var migration = CreateMigration(store, schemaBuilder, logger);

            var version = await migration.UpdateFrom5Async();

            Assert.Equal(6, version);
            Assert.True(await ColumnExistsAsync(schemaBuilder));
            Assert.True(await IndexTableIndexCreation.ExistsAsync(schemaBuilder, typeof(AIChatSessionIndex), ClientIdIndexName, _options.AICollectionName));
            Assert.Empty(logger.Errors);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task UpdateFrom5Async_WhenTheColumnAndIndexWereAddedByHand_RecordsTheVersionWithoutAnError()
    {
        var databasePath = DatabasePath();
        var store = await CreateStoreAsync(databasePath);

        try
        {
            await using var session = store.CreateSession();
            var schemaBuilder = new SchemaBuilder(store.Configuration, await session.BeginTransactionAsync(TestContext.Current.CancellationToken));
            await CreateTableWithoutClientIdAsync(schemaBuilder);

            // What an operator runs on a production database before the upgrade reaches it.
            await schemaBuilder.AlterIndexTableAsync<AIChatSessionIndex>(
                table => table.AddColumn<string>("ClientId", column => column.WithLength(255)),
                collection: _options.AICollectionName);
            await schemaBuilder.AlterIndexTableAsync<AIChatSessionIndex>(
                table => table.CreateIndex(ClientIdIndexName, "DocumentId", "ClientId"),
                collection: _options.AICollectionName);

            var logger = new CapturingLogger();
            var migration = CreateMigration(store, schemaBuilder, logger);

            var version = await migration.UpdateFrom5Async();

            Assert.Equal(6, version);
            Assert.True(await ColumnExistsAsync(schemaBuilder));
            Assert.Empty(logger.Errors);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task UpdateFrom5Async_WhenTheColumnWasAddedByHandWithoutTheIndex_AddsTheIndex()
    {
        var databasePath = DatabasePath();
        var store = await CreateStoreAsync(databasePath);

        try
        {
            await using var session = store.CreateSession();
            var schemaBuilder = new SchemaBuilder(store.Configuration, await session.BeginTransactionAsync(TestContext.Current.CancellationToken));
            await CreateTableWithoutClientIdAsync(schemaBuilder);

            await schemaBuilder.AlterIndexTableAsync<AIChatSessionIndex>(
                table => table.AddColumn<string>("ClientId", column => column.WithLength(255)),
                collection: _options.AICollectionName);

            var migration = CreateMigration(store, schemaBuilder, new CapturingLogger());

            var version = await migration.UpdateFrom5Async();

            Assert.Equal(6, version);
            Assert.True(await IndexTableIndexCreation.ExistsAsync(schemaBuilder, typeof(AIChatSessionIndex), ClientIdIndexName, _options.AICollectionName));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task UpdateFrom5Async_WhenTheSchemaChangeFails_LogsTheErrorAndStillRecordsTheVersion()
    {
        var databasePath = DatabasePath();
        var store = await CreateStoreAsync(databasePath);

        try
        {
            await using var session = store.CreateSession();

            // There is no index table, so adding the column to it fails.
            var schemaBuilder = new SchemaBuilder(store.Configuration, await session.BeginTransactionAsync(TestContext.Current.CancellationToken));
            var logger = new CapturingLogger();
            var migration = CreateMigration(store, schemaBuilder, logger);

            var version = await migration.UpdateFrom5Async();

            Assert.Equal(6, version);
            Assert.Single(logger.Errors);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task UpgradeChain_FromTheVersionThatShippedWithoutTheColumn_ReachesTheCurrentVersionWithTheColumn()
    {
        var databasePath = DatabasePath();
        var store = await CreateStoreAsync(databasePath);

        try
        {
            await using var session = store.CreateSession();
            var schemaBuilder = new SchemaBuilder(store.Configuration, await session.BeginTransactionAsync(TestContext.Current.CancellationToken));
            await CreateTableWithoutClientIdAsync(schemaBuilder);

            var migration = CreateMigration(store, schemaBuilder, new CapturingLogger());

            var version = await MigrationChainRunner.RunUpgradeChainAsync(migration, 5);

            Assert.Equal(6, version);
            Assert.True(await ColumnExistsAsync(schemaBuilder));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    [Fact]
    public async Task CreateAsync_CreatesTheColumnAndReturnsTheCurrentVersion()
    {
        var databasePath = DatabasePath();
        var store = await CreateStoreAsync(databasePath);

        try
        {
            await using var session = store.CreateSession();
            var schemaBuilder = new SchemaBuilder(store.Configuration, await session.BeginTransactionAsync(TestContext.Current.CancellationToken));
            var migration = CreateMigration(store, schemaBuilder, new CapturingLogger());

            var version = await migration.CreateAsync();

            Assert.Equal(6, version);
            Assert.True(await ColumnExistsAsync(schemaBuilder));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, databasePath);
        }
    }

    private static AIChatSessionIndexMigrations CreateMigration(IStore store, SchemaBuilder schemaBuilder, ILogger<AIChatSessionIndexMigrations> logger)
        => new(Options.Create(_options), store, logger)
        {
            SchemaBuilder = schemaBuilder,
        };

    // The shape every release before the column existed created.
    private static async Task CreateTableWithoutClientIdAsync(SchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<AIChatSessionIndex>(table => table
            .Column<string>("SessionId", column => column.WithLength(26))
            .Column<string>("ProfileId", column => column.WithLength(26))
            .Column<string>("UserId", column => column.WithLength(255))
            .Column<ChatSessionStatus>("Status")
            .Column<DateTime>("LastActivityUtc"),
            collection: _options.AICollectionName);
    }

    private static async Task<bool> ColumnExistsAsync(SchemaBuilder schemaBuilder)
    {
        var table = schemaBuilder.TablePrefix + schemaBuilder.TableNameConvention.GetIndexTable(typeof(AIChatSessionIndex), _options.AICollectionName);

        await using var command = schemaBuilder.Connection.CreateCommand();
        command.Transaction = schemaBuilder.Transaction;
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info(@table) WHERE name = 'ClientId'";

        var parameter = command.CreateParameter();
        parameter.ParameterName = "@table";
        parameter.Value = table;
        command.Parameters.Add(parameter);

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)) > 0;
    }

    private static string DatabasePath()
        => Path.Combine(Path.GetTempPath(), $"ai-chat-session-index-{Guid.NewGuid():N}.db");

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration
            .UseSqLite($"Data Source={databasePath};Pooling=False")
            .SetTablePrefix(TablePrefix));
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        return store;
    }

    private sealed class CapturingLogger : ILogger<AIChatSessionIndexMigrations>
    {
        private readonly List<LogLevel> _levels = [];

        public IReadOnlyList<LogLevel> Errors => _levels.Where(level => level == LogLevel.Error).ToList();

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => _levels.Add(logLevel);
    }
}
