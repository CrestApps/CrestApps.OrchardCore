using System.Diagnostics;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Testing;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The import ledger of a large move on each database a site can run on.
/// </summary>
public sealed class ImportLedgerDatabaseTests
{
    private const int Rows = 1_000_000;
    private const string RunId = "run";

    // A page a person waits for. The rows are seeded in one statement, so the statistics are as fresh as after a run.
    private static readonly TimeSpan _pageBudget = TimeSpan.FromSeconds(3);

    /// <summary>
    /// A million rows are counted, totalled and paged to the end in the time a person waits for a page.
    /// </summary>
    /// <param name="database">The database.</param>
    [Theory]
    [InlineData(TestDatabaseKind.Sqlite)]
    [InlineData(TestDatabaseKind.PostgreSql)]
    [InlineData(TestDatabaseKind.SqlServer)]
    public async Task AMillionRows_PageWithinBudget(TestDatabaseKind database)
    {
        Assert.SkipUnless(TestDatabase.IsAvailable(database), $"No {database} server is set.");

        // Arrange
        await using var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(ImportLedgerDatabaseTests).Assembly,
            Name = "import-ledger",
            Database = database,
        });
        await host.SetupTenantAsync(ShellSettings.DefaultShellName, "Blank", MoodleConstants.MoveFeature);
        await host.InTenantAsync(ShellSettings.DefaultShellName, SeedAsync);

        // Act & Assert
        await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var ledger = services.GetRequiredService<IImportLedger>();
            var cancellationToken = TestContext.Current.CancellationToken;

            var totals = await WithinAsync("totals", () => ledger.GetTotalsAsync(RunId, cancellationToken));
            var last = await WithinAsync("the last page", () => ledger.PageAsync(new ImportLedgerQuery { RunId = RunId }, Rows - 50, 50, cancellationToken));
            var filtered = await WithinAsync("a page of one outcome", () => ledger.PageAsync(new ImportLedgerQuery { RunId = RunId, SourceKind = "user", Outcome = ImportOutcome.Failed }, 0, 50, cancellationToken));
            var grouped = await WithinAsync("a page of one course", () => ledger.PageAsync(new ImportLedgerQuery { RunId = RunId, GroupId = "7" }, 0, 50, cancellationToken));

            Assert.Equal(Rows, totals.Sum(total => total.Count));
            Assert.Equal(Rows, last.Count);
            Assert.Equal(50, last.Items.Count);
            Assert.Equal(Rows / 10, filtered.Count);
            Assert.Equal(50, filtered.Items.Count);
            Assert.Equal(Rows / 100, grouped.Count);
        });
    }

    private static async Task<T> WithinAsync<T>(string what, Func<Task<T>> read)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await read();
        var elapsed = Stopwatch.GetElapsedTime(started);

        TestContext.Current.TestOutputHelper?.WriteLine($"{what}: {elapsed.TotalMilliseconds:N0} ms");
        Assert.True(elapsed < _pageBudget, $"Reading {what} took {elapsed.TotalSeconds:N1} s, more than {_pageBudget.TotalSeconds} s.");

        return result;
    }

    // One row goes through the ledger, so the document's type is the one it writes; the rest are made in the database.
    private static async Task SeedAsync(IServiceProvider services)
    {
        var store = services.GetRequiredService<IStore>();
        var configuration = store.Configuration;
        var dialect = configuration.SqlDialect;
        var collection = ImportLedgerConstants.CollectionName;
        var documents = dialect.QuoteForTableName(configuration.TablePrefix + configuration.TableNameConvention.GetDocumentTable(collection), configuration.Schema);
        var index = dialect.QuoteForTableName(configuration.TablePrefix + configuration.TableNameConvention.GetIndexTable(typeof(ImportLedgerEntryIndex), collection), configuration.Schema);

        await using (var session = store.CreateSession())
        {
            await new ImportLedger(session, store, services.GetRequiredService<global::OrchardCore.Modules.IClock>()).RecordAsync(
                new ImportRun { ItemId = "first", SourceSystem = "Moodle/lab" },
                [new ImportLedgerResult { Key = new("Moodle/lab", "user", "0") }],
                TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var connection = configuration.ConnectionFactory.CreateConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        string Column(string name) => dialect.QuoteForColumnName(name);

        var type = await connection.ExecuteScalarAsync<string>($"SELECT MAX({Column("Type")}) FROM {documents}");
        var offset = await connection.ExecuteScalarAsync<long>($"SELECT MAX({Column("Id")}) FROM {documents}") + 1_000;
        var digits = string.Join(" UNION ALL ", Enumerable.Range(0, 10).Select(digit => $"SELECT {digit}"));
        var numbers = $"WITH d(n) AS ({digits}), numbers(n) AS (SELECT a.n + 10 * b.n + 100 * c.n + 1000 * e.n + 10000 * f.n + 100000 * g.n FROM d a CROSS JOIN d b CROSS JOIN d c CROSS JOIN d e CROSS JOIN d f CROSS JOIN d g)";

        await connection.ExecuteAsync(
            $$"""
            {{numbers}}
            INSERT INTO {{documents}} ({{Column("Id")}}, {{Column("Type")}}, {{Column("Content")}}, {{Column("Version")}})
            SELECT n + {{offset}}, @type, CONCAT('{"ItemId":"e', n, '","SourceSystem":"Moodle/lab","SourceKind":"user","SourceId":"', n, '","RunId":"run"}'), 1 FROM numbers
            """,
            new { type },
            commandTimeout: 300);

        await connection.ExecuteAsync(
            $$"""
            {{numbers}}
            INSERT INTO {{index}} ({{string.Join(", ", new[] { "DocumentId", "ItemId", "EntryKey", "RunId", "SourceKind", "Outcome", "ReasonCode", "GroupId", "TargetKind", "TargetId", "IsDryRun", "ModifiedUtc" }.Select(Column))}})
            SELECT n + {{offset}}, CONCAT('e', n), CONCAT('key', n), '{{RunId}}', 'user', CASE WHEN n % 10 = 0 THEN 6 ELSE 0 END, CASE WHEN n % 10 = 0 THEN 'Broken' ELSE NULL END, CONCAT('', n % 100), 'User', CONCAT('u', n), @isDryRun, @modifiedUtc FROM numbers
            """,
            new { isDryRun = false, modifiedUtc = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc) },
            commandTimeout: 300);
    }
}
