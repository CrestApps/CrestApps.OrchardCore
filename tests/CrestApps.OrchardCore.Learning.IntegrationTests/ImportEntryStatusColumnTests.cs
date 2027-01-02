using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Environment.Shell;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The status of an import on PostgreSQL, which does not compare a text column with a number.
/// </summary>
public sealed class ImportEntryStatusColumnTests
{
    [Fact]
    public async Task ASiteMadeBefore_FindsItsImports_AfterTheUpdate()
    {
        Assert.SkipUnless(TestDatabase.IsAvailable(TestDatabaseKind.PostgreSql), "No PostgreSQL server is set.");

        // Arrange: the column as sites had it.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ImportEntryStatusColumnTests).Assembly,
            Name = "import-status",
            Database = TestDatabaseKind.PostgreSql,
        });
        await host.SetupTenantAsync(ShellSettings.DefaultShellName, "Blank", MoodleConstants.ImportFeature);
        await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(new ContentTransferEntry { EntryId = "waiting", Status = ContentTransferEntryStatus.Pending, CreatedUtc = DateTime.UtcNow }, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
            await ExecuteAsync(session, "ALTER TABLE {0} ALTER COLUMN \"Status\" TYPE varchar(25)");
        });
        await Assert.ThrowsAnyAsync<Exception>(() => CountAsync(host));

        // Act
        await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var store = services.GetRequiredService<IStore>();
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await new ContentTransferMigrations(store, NullLogger<ContentTransferMigrations>.Instance) { SchemaBuilder = new SchemaBuilder(store.Configuration, transaction) }.UpdateFrom2Async();
            await session.SaveChangesAsync(cancellationToken);
        });

        // Assert
        Assert.Equal(1, await CountAsync(host));
    }

    private static Task<int> CountAsync(OrchardTestHost host)
        => host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ISession>()
            .Query<ContentTransferEntry, ContentTransferEntryIndex>(index => index.Status == ContentTransferEntryStatus.Pending)
            .CountAsync(TestContext.Current.CancellationToken));

    private static async Task ExecuteAsync(ISession session, string sql)
    {
        var configuration = session.Store.Configuration;
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            sql,
            configuration.SqlDialect.QuoteForTableName(configuration.TablePrefix + configuration.TableNameConvention.GetIndexTable(typeof(ContentTransferEntryIndex), collection: null), configuration.Schema));
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
