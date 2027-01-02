using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

public sealed class SiteRestoreServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ABackup_ComesBackInAnotherPlace_AndTheSiteIsSwitchedToIt()
    {
        // Arrange
        var target = new FakeTarget();
        await using var site = await CreateSiteAsync(target);
        var backup = await BackUpAsync(site);
        await site.ExecuteAsync("DELETE FROM Document");
        File.Delete(Path.Combine(site.SiteFolder, "Media", "logo.txt"));

        // Act
        var requested = await RequestAsync(site, SiteRestoreKind.Backup, backup.ItemId);
        var second = await RequestAsync(site, SiteRestoreKind.Backup, backup.ItemId);
        var result = await WorkAsync(site);

        // Assert
        Assert.NotNull(requested);
        Assert.Null(second);
        Assert.Equal((1, 0), result);
        Assert.Equal(("place1", backup.TakenUtc), Assert.Single(target.Switched));
        Assert.Equal("a logo", File.ReadAllText(Path.Combine(target.Folder, "place1", "Media", "logo.txt")));
        Assert.Equal(2L, await CountAsync(Path.Combine(target.Folder, "place1", "yessql.db")));
        var state = await GetStateAsync(site);
        Assert.Null(state.Open);
        Assert.Equal(SiteRestoreStage.Done, state.Newest.Stage);
        Assert.True(state.Newest.IsComplete);
        Assert.Null(state.Newest.Error);
    }

    [Fact]
    public async Task ARestoreThatWasKilledWhileItSwitched_SwitchesAgain_AndCopiesNothing()
    {
        // Arrange
        var target = new FakeTarget();
        await using var site = await CreateSiteAsync(target);
        var moment = site.Clock.UtcNow.AddDays(-1);
        await site.RunAsync<ILeasedWorkQueue<SiteRestore>, bool>(async queue =>
        {
            await queue.EnqueueAsync(new SiteRestore
            {
                SiteId = SiteBackupTestSite.SiteId,
                Kind = SiteRestoreKind.Backup,
                Stage = SiteRestoreStage.Switching,
                PlaceId = "ready",
                RestorePointUtc = moment,
                CreatedUtc = moment,
            }, Token);

            return true;
        });

        // Act
        await WorkAsync(site);

        // Assert
        Assert.Equal(("ready", moment), Assert.Single(target.Switched));
        Assert.Equal(0, target.Created);
        Assert.Equal(0, target.Cleaned);
    }

    [Fact]
    public async Task ARestoreAnotherServerTookOver_IsLeftAlone()
    {
        // Arrange
        var target = new FakeTarget();
        await using var site = await CreateSiteAsync(target);
        var backup = await BackUpAsync(site);
        var restore = await RequestAsync(site, SiteRestoreKind.Backup, backup.ItemId);
        target.OnCreate = () => site.RunAsync<ILeasedWorkQueue<SiteRestore>, SiteRestore>(queue => queue.UpdateAsync(restore.ItemId, stored =>
        {
            stored.OwnerToken = "another";
            stored.FenceToken++;

            return true;
        }, Token));

        // Act
        await WorkAsync(site);

        // Assert: what the other one prepares isn't removed, and it reports how it went.
        Assert.Empty(target.Switched);
        Assert.Equal(1, target.Cleaned);
        var open = (await GetStateAsync(site)).Open;
        Assert.Equal("another", open.OwnerToken);
        Assert.Null(open.Error);
    }

    [Fact]
    public async Task ABusySite_IsNotTriedAgain_AndNothingIsLeft()
    {
        // Arrange
        var target = new FakeTarget { Failure = SiteBackupErrors.SiteBusy };
        await using var site = await CreateSiteAsync(target);
        var backup = await BackUpAsync(site);
        await RequestAsync(site, SiteRestoreKind.Backup, backup.ItemId);

        // Act
        await WorkAsync(site);

        // Assert
        var state = await GetStateAsync(site);
        Assert.Null(state.Open);
        Assert.Equal(SiteBackupErrors.SiteBusy, state.Newest.Error);
        Assert.NotNull(state.Newest.EndedUtc);
        Assert.Equal(2, target.Cleaned);
    }

    [Fact]
    public async Task ADamagedBackup_IsRefused_BeforeTheSiteIsTouched()
    {
        // Arrange
        var target = new FakeTarget();
        await using var site = await CreateSiteAsync(target);
        var backup = await BackUpAsync(site);
        var file = site.ListStore("backups").Single();
        var content = await File.ReadAllBytesAsync(file, Token);
        content[^5] ^= 1;
        await File.WriteAllBytesAsync(file, content, Token);
        await RequestAsync(site, SiteRestoreKind.Backup, backup.ItemId);

        // Act
        await WorkAsync(site);

        // Assert
        Assert.Equal(SiteBackupErrors.BackupDamaged, (await GetStateAsync(site)).Newest.Error);
        Assert.Equal(0, target.Created);
        Assert.Empty(target.Switched);
    }

    [Fact]
    public async Task DuringARestore_NoBackupIsTaken_AndNoneIsRemoved()
    {
        // Arrange
        await using var site = await CreateSiteAsync(new FakeTarget());
        var backup = await BackUpAsync(site);
        await RequestAsync(site, SiteRestoreKind.Backup, backup.ItemId);
        await site.RunAsync<ISiteBackupService, SiteBackup>(service => service.RequestAsync(SiteBackupTestSite.SiteId, SiteBackupReason.Requested, "admin", Token));

        // Act
        await site.WorkAsync();
        var removed = await site.RunAsync<ISiteBackupService, bool>(service => service.RemoveAsync(backup.ItemId, Token));

        // Assert
        Assert.False(removed);
        Assert.Single(site.ListStore("backups"));

        // Once it is done, the backup goes on.
        await WorkAsync(site);
        site.Clock.UtcNow += TimeSpan.FromHours(1);
        await site.WorkAsync();
        Assert.Equal(2, site.ListStore("backups").Length);
    }

    [Fact]
    public async Task EachWeek_OneBackupIsTried_AndTheSiteIsNotSwitched()
    {
        // Arrange
        var target = new FakeTarget();
        await using var site = await CreateSiteAsync(target);
        var without = await RequestDrillAsync(site);
        await BackUpAsync(site);

        // Act
        var first = await RequestDrillAsync(site);
        await WorkAsync(site);
        site.Clock.UtcNow += TimeSpan.FromDays(6);
        var tooSoon = await RequestDrillAsync(site);
        site.Clock.UtcNow += TimeSpan.FromDays(1);
        var next = await RequestDrillAsync(site);

        // Assert
        Assert.Null(without);
        Assert.Equal(SiteRestoreKind.Drill, first.Kind);
        Assert.Null(tooSoon);
        Assert.NotNull(next);
        Assert.Equal(1, target.Created);
        Assert.Equal(2, target.Cleaned);
        Assert.Empty(target.Switched);
        Assert.Null((await GetStateAsync(site)).Newest);
        var drill = await site.RunAsync<ISiteRestoreService, SiteRestore>(service => service.FindNewestDrillAsync(Token));
        Assert.Equal(first.ItemId, drill.ItemId);
        Assert.Null(drill.Error);
    }

    [Fact]
    public async Task AFailedTry_IsTold()
    {
        // Arrange
        var alerts = new Mock<ISiteBackupAlertSender>();
        await using var site = await CreateSiteAsync(new FakeTarget(), services => services.AddSingleton(alerts.Object));
        await BackUpAsync(site);
        await RequestDrillAsync(site);
        Directory.Delete(Path.Combine(site.Options.Folder, "sites", SiteBackupTestSite.SiteId), recursive: true);

        // Act
        await WorkAsync(site);

        // Assert
        alerts.Verify(sender => sender.SendDrillFailedAsync(It.Is<SiteRestore>(restore => restore.Error != null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhatTheSiteWasBefore_ComesBack_WithoutARestorePoint()
    {
        // Arrange
        var target = new FakeTarget();
        await using var site = await CreateSiteAsync(target);
        await site.RunAsync<ISiteRestoreService, SiteRestore>(service => service.RequestAsync(new SiteRestoreRequest { SiteId = SiteBackupTestSite.SiteId, Kind = SiteRestoreKind.Previous, PlaceId = "kept" }, Token));

        // Act
        await WorkAsync(site);

        // Assert
        Assert.Equal(("kept", null), Assert.Single(target.Switched));
        Assert.Equal(0, target.Created);
    }

    private static async Task<SiteBackupTestSite> CreateSiteAsync(FakeTarget target, Action<IServiceCollection> configure = null)
    {
        var site = await SiteBackupTestSite.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<ISiteRestoreTarget>(target);
            configure?.Invoke(services);
        });
        target.Folder = Path.Combine(Path.GetDirectoryName(site.SiteFolder), "places");
        await site.ExecuteAsync("CREATE TABLE Document (Id INTEGER PRIMARY KEY, Content TEXT); INSERT INTO Document (Content) VALUES ('one'), ('two')");
        site.WriteFile(Path.Combine("Media", "logo.txt"), "a logo");

        return site;
    }

    private static async Task<SiteBackup> BackUpAsync(SiteBackupTestSite site)
    {
        await site.RunAsync<ISiteBackupService, SiteBackup>(service => service.RequestAsync(SiteBackupTestSite.SiteId, SiteBackupReason.Requested, "admin", Token));
        Assert.Equal((1, 0), await site.WorkAsync());

        return (await site.RunAsync<ISiteBackupService, IReadOnlyDictionary<string, SiteBackupState>>(service => service.GetStatesAsync([SiteBackupTestSite.SiteId], Token)))[SiteBackupTestSite.SiteId].Newest;
    }

    private static Task<SiteRestore> RequestAsync(SiteBackupTestSite site, SiteRestoreKind kind, string backupId)
        => site.RunAsync<ISiteRestoreService, SiteRestore>(service => service.RequestAsync(new SiteRestoreRequest { SiteId = SiteBackupTestSite.SiteId, Kind = kind, BackupId = backupId }, Token));

    private static Task<SiteRestore> RequestDrillAsync(SiteBackupTestSite site)
        => site.RunAsync<ISiteRestoreService, SiteRestore>(service => service.RequestDueDrillAsync(Token));

    private static Task<(int Done, int Failed)> WorkAsync(SiteBackupTestSite site)
        => site.RunAsync<LeasedWorkRunner<SiteRestore>, (int, int)>(runner => runner.RunDueAsync(Token));

    private static Task<SiteRestoreState> GetStateAsync(SiteBackupTestSite site)
        => site.RunAsync<ISiteRestoreService, SiteRestoreState>(service => service.GetStateAsync(SiteBackupTestSite.SiteId, Token));

    private static async Task<object> CountAsync(string file)
    {
        await using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Document";

        return await command.ExecuteScalarAsync(Token);
    }

    private sealed class FakeTarget : ISiteRestoreTarget
    {
        public string Folder { get; set; }

        public string Failure { get; init; }

        public Func<Task> OnCreate { get; set; }

        public int Created { get; private set; }

        public int Cleaned { get; private set; }

        public List<(string PlaceId, DateTime? RestorePointUtc)> Switched { get; } = [];

        public async Task<SiteRestorePlace> CreatePlaceAsync(string siteId, CancellationToken cancellationToken = default)
        {
            if (OnCreate is not null)
            {
                await OnCreate();
            }

            var id = $"place{++Created}";
            var folder = Path.Combine(Folder, id);
            Directory.CreateDirectory(folder);

            return new SiteRestorePlace(id, folder, new SiteDatabase
            {
                Provider = SiteBackupDatabaseProviders.Sqlite,
                ConnectionString = $"Data Source={Path.Combine(folder, "yessql.db")}",
            });
        }

        public Task RemoveUnusedPlacesAsync(string siteId, CancellationToken cancellationToken = default)
        {
            Cleaned++;

            return Task.CompletedTask;
        }

        public Task<string> SwitchAsync(string siteId, string placeId, DateTime? restorePointUtc, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw new SiteBackupException(Failure);
            }

            Switched.Add((placeId, restorePointUtc));

            return Task.FromResult<string>(null);
        }

        public Task<string> ReleaseAsync(string siteId, bool skipCatchUp = false, CancellationToken cancellationToken = default)
            => Task.FromResult<string>(null);

        public Task<string> RemoveKeptAsync(string siteId, string placeId, CancellationToken cancellationToken = default)
            => Task.FromResult<string>(null);

        public Task<SiteRestoreTargetState> GetStateAsync(string siteId, CancellationToken cancellationToken = default)
            => Task.FromResult(new SiteRestoreTargetState());
    }
}
