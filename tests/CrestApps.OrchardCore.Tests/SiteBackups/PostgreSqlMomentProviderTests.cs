using System.Diagnostics;
using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core;
using CrestApps.OrchardCore.SiteBackups.Core.Providers;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// One database of a real PostgreSQL server is copied as it was at a moment, and the live server goes on.
/// </summary>
public sealed class PostgreSqlMomentProviderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ADatabase_IsCopiedAsItWasAtTheMoment()
    {
        // Arrange
        await using var server = await PostgreSqlTestServer.StartAsync();
        using var folder = new TemporaryFolder();
        await CreateSitesAsync(server, sites: 2, rows: 100);
        await server.TakeBaseBackupAsync("first");
        await server.ExecuteAsync("site_1", "INSERT INTO document SELECT n, 'later' FROM generate_series(101, 150) n");
        var moment = await GetNowAsync(server);
        await server.ExecuteAsync("site_1", "DELETE FROM document");
        await server.ArchiveLogAsync();
        var provider = CreateProvider(server);
        var database = Describe(server, "site_1");

        // Act
        var range = provider.GetRange(database);
        var copy = await provider.CopyAsync(database, moment, folder.Path, Token);

        // Assert
        Assert.InRange(moment, range.FromUtc, range.ToUtc);
        Assert.Equal(moment, copy.TakenUtc);
        Assert.Equal(150, copy.Rows["document"]);
        Assert.Equal(0L, await server.ExecuteAsync("site_1", "SELECT COUNT(*) FROM document"));
        Assert.Equal(Path.GetFileName(copy.FilePath), Path.GetFileName(Assert.Single(Directory.GetFileSystemEntries(folder.Path), entry => !entry.EndsWith("server.log", StringComparison.Ordinal))));

        // It comes back beside the live one.
        await server.ExecuteAsync("postgres", "CREATE DATABASE restored");
        var target = Describe(server, "restored");
        var restorer = new PostgreSqlSiteBackupProvider(CreateTools(), new TestClock(moment));
        await restorer.RestoreAsync(new SiteBackupDatabase { Format = copy.Format }, copy.FilePath, target, Token);
        Assert.Equal(150L, await server.ExecuteAsync("restored", "SELECT COUNT(*) FROM document"));
    }

    [Fact]
    public async Task AMomentOutsideTheLog_IsRefused()
    {
        // Arrange
        await using var server = await PostgreSqlTestServer.StartAsync();
        using var folder = new TemporaryFolder();
        await CreateSitesAsync(server, sites: 1, rows: 10);
        var before = (await GetNowAsync(server)).AddMinutes(-5);
        await server.TakeBaseBackupAsync("first");
        await server.ExecuteAsync("site_1", "DELETE FROM document");
        await server.ArchiveLogAsync();
        var provider = CreateProvider(server);
        var database = Describe(server, "site_1");

        // Act
        var tooEarly = await Assert.ThrowsAsync<SiteBackupException>(() => provider.CopyAsync(database, before, folder.Path, Token));
        var tooLate = await Assert.ThrowsAsync<SiteBackupException>(() => provider.CopyAsync(database, before.AddHours(1), folder.Path, Token));

        // Assert
        Assert.Equal(SiteBackupErrors.MomentUnavailable, tooEarly.Error);
        Assert.Equal(SiteBackupErrors.MomentUnavailable, tooLate.Error);
    }

    [Fact]
    public void AServerWithoutAnArchive_HasNoMoments()
    {
        // Arrange
        var provider = CreateProvider(new PostgreSqlArchiveOptions { Server = "db1.internal" });

        // Assert
        Assert.Null(provider.GetRange(new SiteDatabase { ConnectionString = "Host=db2.internal;Database=site" }));
        Assert.Null(provider.GetRange(new SiteDatabase { ConnectionString = "Host=db1.internal;Database=site" }));
    }

    /// <summary>
    /// How long a site is away when it is restored to a moment, by how many databases its server has. Run it by hand to
    /// measure a machine; the results are in the plan next to A8.
    /// </summary>
    [Theory(Explicit = true)]
    [InlineData(5)]
    [InlineData(50)]
    [InlineData(200)]
    public async Task Measure(int sites)
    {
        // Arrange
        await using var server = await PostgreSqlTestServer.StartAsync();
        using var folder = new TemporaryFolder();
        await CreateSitesAsync(server, sites, rows: 20_000);
        await server.TakeBaseBackupAsync("first");

        for (var site = 1; site <= sites; site++)
        {
            await server.ExecuteAsync($"site_{site}", "INSERT INTO document SELECT n, repeat(md5(n::text), 15) FROM generate_series(20001, 22000) n");
        }

        var moment = await GetNowAsync(server);
        await server.ExecuteAsync("site_1", "DELETE FROM document");
        await server.ArchiveLogAsync();
        var size = (decimal)await server.ExecuteAsync("postgres", "SELECT SUM(pg_database_size(oid)) FROM pg_database");
        var log = new DirectoryInfo(server.LogFolder).EnumerateFiles().Sum(file => file.Length);

        // Act
        var started = Stopwatch.GetTimestamp();
        var copy = await CreateProvider(server).CopyAsync(Describe(server, "site_1"), moment, folder.Path, Token);
        var copied = Stopwatch.GetElapsedTime(started);
        await server.ExecuteAsync("postgres", "CREATE DATABASE restored");
        await new PostgreSqlSiteBackupProvider(CreateTools(), new TestClock(moment)).RestoreAsync(new SiteBackupDatabase { Format = copy.Format }, copy.FilePath, Describe(server, "restored"), Token);

        // Assert
        Assert.Equal(22_000, copy.Rows["document"]);
        TestContext.Current.TestOutputHelper.WriteLine($"{sites} databases, {size / 1024 / 1024:N0} MB, {log / 1024 / 1024:N0} MB of log: copied after {copied.TotalSeconds:N1} s, restored after {Stopwatch.GetElapsedTime(started).TotalSeconds:N1} s");
    }

    private static async Task CreateSitesAsync(PostgreSqlTestServer server, int sites, int rows)
    {
        for (var site = 1; site <= sites; site++)
        {
            await server.ExecuteAsync("postgres", $"CREATE DATABASE site_{site}");
            await server.ExecuteAsync($"site_{site}", $"CREATE TABLE document AS SELECT n AS id, repeat(md5(n::text), 15) AS content FROM generate_series(1, {rows}) n; ALTER TABLE document ADD PRIMARY KEY (id)");
        }
    }

    // A moment of the server's clock, by which the log has the time of each commit.
    private static async Task<DateTime> GetNowAsync(PostgreSqlTestServer server)
        => ((DateTime)await server.ExecuteAsync("postgres", "SELECT clock_timestamp()")).ToUniversalTime();

    private static SiteDatabase Describe(PostgreSqlTestServer server, string database)
        => new() { Provider = SiteBackupDatabaseProviders.PostgreSql, ConnectionString = server.GetConnectionString(database) };

    private static PostgreSqlMomentProvider CreateProvider(PostgreSqlTestServer server)
        => CreateProvider(server.Archive);

    private static PostgreSqlMomentProvider CreateProvider(PostgreSqlArchiveOptions archive)
        => new(
            CreateTools(),
            Microsoft.Extensions.Options.Options.Create(new SiteBackupsOptions { PostgreSqlArchives = [archive] }),
            new TestClock(DateTime.UtcNow),
            NullLogger<PostgreSqlMomentProvider>.Instance);

    private static PostgreSqlTools CreateTools()
        => new(Microsoft.Extensions.Options.Options.Create(new SiteBackupsOptions()));

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("ca-moment-").FullName;

        public void Dispose()
            => Directory.Delete(Path, recursive: true);
    }
}
