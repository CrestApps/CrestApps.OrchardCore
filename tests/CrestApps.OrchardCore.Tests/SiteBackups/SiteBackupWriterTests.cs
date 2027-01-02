using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core.Providers;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using Microsoft.Data.Sqlite;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// A backup holds the whole site at one moment, stores nothing twice, and is refused when any part of it was changed.
/// </summary>
public sealed class SiteBackupWriterTests
{
    private const string FirstId = "4backup000000000000000000a";
    private const string SecondId = "4backup000000000000000000b";

    [Fact]
    public async Task ABackup_HoldsTheDatabaseAndEveryFile_AndNothingOfItCanBeReadInTheFolder()
    {
        // Arrange
        await using var site = await CreateSiteAsync();

        // Act
        var result = await site.WriteAsync();
        var (folder, database) = await ExtractAsync(site, result.Manifest.BackupId);

        // Assert
        Assert.Equal("learner@example.com", await ScalarAsync(database, "SELECT Email FROM Learner"));
        Assert.Equal(1, result.Manifest.Database.Rows["Learner"]);
        Assert.Equal("<p>Welcome</p>", await File.ReadAllTextAsync(Path.Combine(folder, "Media", "welcome.html"), TestContext.Current.CancellationToken));
        Assert.Equal("key", await File.ReadAllTextAsync(Path.Combine(folder, "DataProtection-Keys", "key-1.xml"), TestContext.Current.CancellationToken));
        Assert.True(result.Manifest.HasDataProtectionKeys);
        Assert.DoesNotContain(result.Manifest.Files, file => file.Path.StartsWith("yessql.db", StringComparison.Ordinal));
        Assert.Empty(Directory.GetDirectories(site.WorkFolder, FirstId, SearchOption.AllDirectories));

        foreach (var file in Directory.GetFiles(site.Options.Folder, "*", SearchOption.AllDirectories))
        {
            var content = System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken));
            Assert.DoesNotContain("learner@example.com", content, StringComparison.Ordinal);
            Assert.DoesNotContain("Welcome", content, StringComparison.Ordinal);
            Assert.DoesNotContain("welcome", file, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ASecondBackupOfASiteThatDidNotChange_StoresNoFileTwice()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        site.WriteFile("Media/copy.html", "<p>Welcome</p>");
        var first = await site.WriteAsync(FirstId);
        var contents = site.ListStore("content");
        site.Clock.UtcNow += TimeSpan.FromDays(1);

        // Act
        var second = await site.WriteAsync(SecondId);
        var unchanged = site.ListStore("content");
        site.WriteFile("Media/new.html", "<p>New</p>");
        site.Clock.UtcNow += TimeSpan.FromDays(1);
        await site.WriteAsync("4backup000000000000000000c");

        // Assert: the database, the page and the key. The copy of the page has the same content.
        Assert.Equal(3, contents.Length);
        Assert.Equal(contents, unchanged);
        Assert.Equal(first.Manifest.Files.Count, second.Manifest.Files.Count);
        Assert.True(second.StoredSize < first.StoredSize);
        Assert.Equal(contents.Length + 1, site.ListStore("content").Length);
        Assert.Equal(3, site.ListStore("backups").Length);
    }

    [Fact]
    public async Task ABackupUnderConstantWrites_HasEveryEnrollmentWithItsProgress()
    {
        // Arrange: each enrollment is saved in one transaction with its progress, like a site saves it.
        await using var site = await CreateSiteAsync();
        await site.ExecuteAsync("PRAGMA journal_mode=WAL; CREATE TABLE Enrollment (Id INTEGER PRIMARY KEY); CREATE TABLE Progress (EnrollmentId INTEGER, Body TEXT);");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var committed = new SemaphoreSlim(0);
        var written = 0;
        var writing = Task.Run(async () =>
        {
            await using var connection = new SqliteConnection($"Data Source={site.DatabaseFile};Pooling=False");
            await connection.OpenAsync(CancellationToken.None);

            while (!stop.IsCancellationRequested)
            {
                await using var transaction = await connection.BeginTransactionAsync(CancellationToken.None);
                await using var command = connection.CreateCommand();
                command.Transaction = (SqliteTransaction)transaction;
                command.CommandText = "INSERT INTO Enrollment DEFAULT VALUES; INSERT INTO Progress VALUES (last_insert_rowid(), hex(randomblob(500)));";
                await command.ExecuteNonQueryAsync(CancellationToken.None);
                await transaction.CommitAsync(CancellationToken.None);
                Interlocked.Increment(ref written);
                committed.Release();
            }
        }, TestContext.Current.CancellationToken);
        var counts = new List<long>();

        // Act
        for (var index = 0; index < 5; index++)
        {
            // The next backup starts after an enrollment that the one before can't have.
            while (committed.Wait(0, TestContext.Current.CancellationToken))
            {
            }

            await committed.WaitAsync(TestContext.Current.CancellationToken);
            var result = await site.WriteAsync($"4backup00000000000000000{index}a");
            site.Clock.UtcNow += TimeSpan.FromHours(1);
            var (_, database) = await ExtractAsync(site, result.Manifest.BackupId);

            counts.Add((long)await ScalarAsync(database, "SELECT COUNT(*) FROM Enrollment"));
            Assert.Equal(counts[^1], await ScalarAsync(database, "SELECT COUNT(*) FROM Enrollment e JOIN Progress p ON p.EnrollmentId = e.Id"));
            Assert.Equal(counts[^1], await ScalarAsync(database, "SELECT COUNT(*) FROM Progress"));
            Assert.Equal(counts[^1], result.Manifest.Database.Rows["Enrollment"]);
        }

        await stop.CancelAsync();
        await writing;

        // Assert
        Assert.Equal(counts.Order(), counts);
        Assert.True(counts[^1] > counts[0], $"Nothing was written between the backups, {written} in all.");
    }

    [Fact]
    public async Task ABackupWithAPartThatWasChangedCutOffOrTakenAway_IsRefused()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        var result = await site.WriteAsync();
        var page = result.Manifest.Files.Single(file => file.Path == "Media/welcome.html");
        var content = site.ListStore("content").Single(file => Path.GetFileName(file) == page.Blob);
        var bytes = await File.ReadAllBytesAsync(content, TestContext.Current.CancellationToken);

        // Act & Assert
        await File.WriteAllBytesAsync(content, bytes[..^1], TestContext.Current.CancellationToken);
        await AssertRefusedAsync();

        // A sealed part of the same site that belongs somewhere else.
        File.Copy(site.ListStore("content").First(file => file != content), content, overwrite: true);
        await AssertRefusedAsync();

        File.Delete(content);
        await AssertRefusedAsync();

        await File.WriteAllBytesAsync(content, bytes, TestContext.Current.CancellationToken);
        await ExtractAsync(site, FirstId);

        async Task AssertRefusedAsync()
            => Assert.Equal(SiteBackupErrors.BackupDamaged, (await Assert.ThrowsAsync<SiteBackupException>(() => ExtractAsync(site, FirstId))).Error);
    }

    [Fact]
    public async Task TheManifestOfAnotherBackup_PutInItsPlace_IsRefused()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        await site.WriteAsync(FirstId);
        site.Clock.UtcNow += TimeSpan.FromDays(1);
        await site.WriteAsync(SecondId);
        var manifests = site.ListStore("backups");

        // Act
        File.Copy(manifests[0], manifests[1], overwrite: true);
        var exception = await Assert.ThrowsAsync<SiteBackupException>(() => ExtractAsync(site, SecondId));

        // Assert
        Assert.Equal(SiteBackupErrors.BackupDamaged, exception.Error);
    }

    [Fact]
    public async Task ABackupThatIsStopped_IsNotThere_AndTheNextOneIsWhole()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => site.RunAsync<SiteBackupWriter, SiteBackupResult>(writer => writer.WriteAsync(site.Source, FirstId, stopped.Token)));
        var afterTheStop = site.ListStore("backups");
        await site.WriteAsync(SecondId);

        // Assert
        Assert.Empty(afterTheStop);
        await ExtractAsync(site, SecondId);
    }

    [Fact]
    public async Task AfterAKeyIsReplaced_TheNextBackupNeedsOnlyTheNewKey()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        await site.WriteAsync(FirstId);
        site.Clock.UtcNow += TimeSpan.FromDays(1);
        site.Options.EncryptionKey = SiteBackupTestSite.OtherKey;
        site.Options.PreviousEncryptionKeys = [SiteBackupTestSite.Key];
        var rotated = Microsoft.Extensions.Options.Options.Create(site.Options);
        var cipher = new CrestApps.OrchardCore.SiteBackups.Core.Encryption.SiteBackupCipher(rotated);
        var store = new CrestApps.OrchardCore.SiteBackups.Core.Stores.FolderSiteBackupStore(rotated, site.Clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<CrestApps.OrchardCore.SiteBackups.Core.Stores.FolderSiteBackupStore>.Instance);
        var writer = new SiteBackupWriter(store, cipher, new SiteBackupReader(store, cipher), await site.RunAsync<SiteBackupWorkFolders, SiteBackupWorkFolders>(Task.FromResult), [new SqliteSiteBackupProvider(site.Clock)], site.Clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<SiteBackupWriter>.Instance);

        // Act
        await writer.WriteAsync(site.Source, SecondId, TestContext.Current.CancellationToken);
        site.Options.PreviousEncryptionKeys = [];
        var reader = new SiteBackupReader(store, new CrestApps.OrchardCore.SiteBackups.Core.Encryption.SiteBackupCipher(rotated));
        var manifest = await reader.ReadManifestAsync(SiteBackupTestSite.SiteId, SecondId, TestContext.Current.CancellationToken);

        // Assert
        await reader.ExtractFilesAsync(manifest, Path.Combine(site.WorkFolder, "rotated"), TestContext.Current.CancellationToken);
        Assert.Equal("<p>Welcome</p>", await File.ReadAllTextAsync(Path.Combine(site.WorkFolder, "rotated", "Media", "welcome.html"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<SiteBackupException>(() => reader.ReadManifestAsync(SiteBackupTestSite.SiteId, FirstId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASiteOnAnotherKindOfDatabase_SaysThatItCannotBeBackedUp()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        var source = site.Source;
        source.Database.Provider = "SqlConnection";

        // Act
        var exception = await Assert.ThrowsAsync<SiteBackupException>(() => site.RunAsync<SiteBackupWriter, SiteBackupResult>(writer => writer.WriteAsync(source, FirstId, TestContext.Current.CancellationToken)));

        // Assert
        Assert.Equal(SiteBackupErrors.DatabaseNotSupported, exception.Error);
        Assert.True(exception.NeedsPerson);
    }

    private static async Task<SiteBackupTestSite> CreateSiteAsync()
    {
        var site = await SiteBackupTestSite.CreateAsync();
        await site.ExecuteAsync("CREATE TABLE Learner (Id INTEGER PRIMARY KEY, Email TEXT); INSERT INTO Learner (Email) VALUES ('learner@example.com');");
        site.WriteFile("Media/welcome.html", "<p>Welcome</p>");
        site.WriteFile("DataProtection-Keys/key-1.xml", "key");

        return site;
    }

    private static async Task<(string Folder, string Database)> ExtractAsync(SiteBackupTestSite site, string backupId)
    {
        var folder = Path.Combine(site.WorkFolder, "extracted", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var database = Path.Combine(folder, "restored.db");
        await site.RunAsync<SiteBackupReader, bool>(async reader =>
        {
            var manifest = await reader.ReadManifestAsync(SiteBackupTestSite.SiteId, backupId, TestContext.Current.CancellationToken);
            await reader.ExtractDatabaseAsync(manifest, Path.Combine(folder, "database"), TestContext.Current.CancellationToken);
            await reader.ExtractFilesAsync(manifest, Path.Combine(folder, "files"), TestContext.Current.CancellationToken);
            await new SqliteSiteBackupProvider(site.Clock).RestoreAsync(
                manifest.Database,
                Path.Combine(folder, "database"),
                new SiteDatabase { Provider = manifest.Database.Provider, ConnectionString = $"Data Source={database}" },
                TestContext.Current.CancellationToken);

            return true;
        });

        return (Path.Combine(folder, "files"), database);
    }

    private static async Task<object> ScalarAsync(string database, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={database};Pooling=False");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
