using System.Diagnostics;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Services;
using CrestApps.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Data.Migration.Records;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// A tenant loads the key of the keyed hashes only after the request that started it ends. While it starts, its
/// migrations hold the activation's transaction, and SQLite lets one writer in at a time, so loading the key then would
/// wait out the busy timeout and fail. A tenant upgraded with a pending migration and no key starts without waiting, and
/// has its key right after.
/// </summary>
[Collection(LearningSiteCollection.Name)]
public sealed class KeyedHashKeyTenantStartTests
{
    // The AI upgrade step that turns on AI Agent, which is already on here, so running it again only records it.
    private const string PendingMigration = "CrestApps.OrchardCore.AI.Migrations.AIAgentUpgradeMigrations";

    private readonly LearningSiteFixture _fixture;

    public KeyedHashKeyTenantStartTests(LearningSiteFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ATenantUpgradedWithAPendingMigrationAndNoKey_StartsWithoutWaiting_AndHasItsKeyRightAfter()
    {
        // Arrange: the tenant has no key yet, and a migration runs when it starts.
        var cancellationToken = TestContext.Current.CancellationToken;

        await _fixture.InTenantAsync(async services =>
        {
            var collection = services.GetRequiredService<IOptions<YesSqlStoreOptions>>().Value.DefaultCollectionName;

            await using var session = services.GetRequiredService<IStore>().CreateSession();

            foreach (var key in await session.Query<KeyedHashKeyDocument>(collection).ListAsync(cancellationToken))
            {
                session.Delete(key, collection);
            }

            var record = await session.Query<DataMigrationRecord>().FirstOrDefaultAsync(cancellationToken);
            Assert.True(record.DataMigrations.RemoveAll(migration => migration.DataMigrationClass == PendingMigration) > 0);

            await session.SaveAsync(record, false, null, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        });

        Assert.True(string.IsNullOrEmpty(await ReadKeyAsync()));

        await _fixture.ShellHost.ReleaseShellContextAsync(DefaultSettings());

        // Act: the first request starts the tenant, which runs the pending migration.
        using var client = await _fixture.CreateClientAsync();
        var timer = Stopwatch.StartNew();
        using var response = await client.GetAsync(string.Empty, cancellationToken);
        timer.Stop();

        // Assert: the start didn't wait out the database's busy timeout, the migration ran, and the key is there right
        // after the request.
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(20), $"The first request took {timer.Elapsed}.");
        Assert.True(await MigrationRanAsync(), "The pending migration did not run when the tenant started.");
        Assert.True(await WaitForKeyAsync(), "The key was not saved after the tenant started.");
    }

    private ShellSettings DefaultSettings()
        => _fixture.ShellHost.TryGetSettings(ShellSettings.DefaultShellName, out var settings)
            ? settings
            : throw new InvalidOperationException("No Default tenant.");

    private Task<string> ReadKeyAsync()
        => _fixture.InTenantAsync(services => new YesSqlKeyedHashKeyStore(
                services.GetRequiredService<IStore>(),
                services.GetRequiredService<IOptions<YesSqlStoreOptions>>())
            .GetProtectedKeyAsync(TestContext.Current.CancellationToken));

    private Task<bool> MigrationRanAsync()
        => _fixture.InTenantAsync(async services =>
        {
            await using var session = services.GetRequiredService<IStore>().CreateSession();
            var record = await session.Query<DataMigrationRecord>().FirstOrDefaultAsync(TestContext.Current.CancellationToken);

            return record.DataMigrations.Any(migration => migration.DataMigrationClass == PendingMigration);
        });

    private async Task<bool> WaitForKeyAsync()
    {
        // The key is saved by a job that runs once the request has ended.
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (!string.IsNullOrEmpty(await ReadKeyAsync()))
            {
                return true;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        return false;
    }
}
