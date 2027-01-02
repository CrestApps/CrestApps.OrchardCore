using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// When a site is backed up, what happens when that fails or the server stops, and what is removed later.
/// </summary>
public sealed class SiteBackupServiceTests
{
    [Fact]
    public async Task ASiteIsBackedUp_WhenItIsDue_AndNotBefore()
    {
        // Arrange
        await using var site = await CreateSiteAsync();

        // Act & Assert
        Assert.Equal(1, await RequestDueAsync(site));
        Assert.Equal(0, await RequestDueAsync(site));
        Assert.Equal((1, 0), await site.WorkAsync());

        site.Clock.UtcNow += TimeSpan.FromHours(23);
        Assert.Equal(0, await RequestDueAsync(site));

        // It was asked for at three, so it is asked for at three again, however long the last one took.
        site.Clock.UtcNow += TimeSpan.FromMinutes(58);
        Assert.Equal(1, await RequestDueAsync(site));
        Assert.Equal((1, 0), await site.WorkAsync());

        var state = await GetStateAsync(site);
        Assert.True(state.Newest.IsComplete);
        Assert.Equal(1, state.Newest.FileCount);
        Assert.True(state.Newest.DatabaseSize > 0);
        Assert.Null(state.Open);
        Assert.Null(state.Failed);
        Assert.Equal(2, site.ListStore("backups").Length);
    }

    [Fact]
    public async Task ASiteWhosePlanHasNoBackups_IsBackedUpOnlyWhenSomebodyAsks()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        site.Subject = site.Subject with { EveryHours = 0 };

        // Act
        var due = await RequestDueAsync(site);
        var first = await RequestAsync(site);
        var second = await RequestAsync(site);

        // Assert
        Assert.Equal(0, due);
        Assert.Equal(first.ItemId, second.ItemId);
        Assert.Equal(SiteBackupReason.Requested, first.Reason);
        Assert.Equal("admin", first.RequestedBy);
    }

    [Fact]
    public async Task ABackupThatKeepsFailing_IsTriedThreeTimes_AndPeopleAreToldOnce()
    {
        // Arrange
        var alerts = new Mock<ISiteBackupAlertSender>();
        await using var site = await CreateSiteAsync(services => services.AddSingleton(alerts.Object));
        File.Delete(site.DatabaseFile);

        // Act: a day of trying, every half hour.
        for (var index = 0; index < 36; index++)
        {
            await RequestDueAsync(site);
            await site.WorkAsync();
            site.Clock.UtcNow += TimeSpan.FromMinutes(30);
        }

        // Assert
        var state = await GetStateAsync(site);
        Assert.Equal(SiteBackupErrors.DatabaseUnavailable, state.Failed.Error);
        Assert.Null(state.Newest);
        Assert.Empty(site.ListStore("backups"));
        alerts.Verify(alert => alert.SendFailedAsync(It.IsAny<SiteBackup>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ABackupOfAServerThatWasKilled_IsTakenByAnother_AndWhatWasLeftIsCleanedUp()
    {
        // Arrange: a server claimed the work, stored content, and was gone.
        await using var site = await CreateSiteAsync();
        var backup = await RequestAsync(site);
        await site.RunAsync<ILeasedWorkQueue<SiteBackup>, int>(async queue => (await queue.ClaimDueAsync(1, TimeSpan.FromMinutes(10), TestContext.Current.CancellationToken)).Count);
        var store = site.Services.GetRequiredService<ISiteBackupStore>();
        var leftBehind = $"sites/{SiteBackupTestSite.SiteId}/content/ab/{new string('a', 64)}";
        await store.WriteAsync(leftBehind, (stream, token) => stream.WriteAsync(new byte[] { 1 }, token).AsTask(), TestContext.Current.CancellationToken);

        // Act
        var tooEarly = await site.WorkAsync();
        site.Clock.UtcNow += TimeSpan.FromMinutes(11);
        var later = await site.WorkAsync();

        // Assert
        Assert.Equal((0, 0), tooEarly);
        Assert.Equal((1, 0), later);
        Assert.Equal(backup.ItemId, (await GetStateAsync(site)).Newest.ItemId);
        Assert.Null(await store.OpenReadAsync(leftBehind, TestContext.Current.CancellationToken));
        Assert.Equal(2, site.ListStore("content").Length);
    }

    [Fact]
    public async Task OlderBackups_GoWithWhatOnlyTheyHeld_AndWithTheirRows()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        site.Subject = site.Subject with { KeepDays = 3 };
        site.WriteFile("Media/only-in-the-first.html", "old");
        await BackUpAsync(site);
        File.Delete(Path.Combine(site.SiteFolder, "Media", "only-in-the-first.html"));

        // Act
        for (var day = 0; day < 5; day++)
        {
            site.Clock.UtcNow += TimeSpan.FromDays(1);
            await BackUpAsync(site);
        }

        // Assert: what is left is the database and the page that every backup has.
        Assert.Equal(3, site.ListStore("backups").Length);
        Assert.Equal(2, site.ListStore("content").Length);
        Assert.Equal(3, (await PageAsync(site)).TotalCount);
    }

    [Fact]
    public async Task ABackupThatIsRemoved_LeavesTheOthersWhole()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        site.WriteFile("Media/second.html", "second");
        await BackUpAsync(site);
        site.Clock.UtcNow += TimeSpan.FromDays(1);
        File.Delete(Path.Combine(site.SiteFolder, "Media", "second.html"));
        await BackUpAsync(site);
        var oldest = (await PageAsync(site)).Backups[^1];

        // Act
        var removed = await site.RunAsync<ISiteBackupService, bool>(service => service.RemoveAsync(oldest.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(removed);
        Assert.Single(site.ListStore("backups"));
        Assert.Equal(2, site.ListStore("content").Length);
        Assert.Equal(1, (await PageAsync(site)).TotalCount);
        var manifest = await site.RunAsync<SiteBackupReader, SiteBackupManifest>(reader => reader.ReadNewestManifestAsync(SiteBackupTestSite.SiteId, TestContext.Current.CancellationToken));
        await site.RunAsync<SiteBackupReader, bool>(async reader =>
        {
            await reader.ExtractFilesAsync(manifest, Path.Combine(site.WorkFolder, "check"), TestContext.Current.CancellationToken);

            return true;
        });
    }

    [Fact]
    public async Task TheBackupsOfASiteThatWasRemoved_StayAsLongAsTheyWouldHave_AndThenAllGo()
    {
        // Arrange
        await using var site = await CreateSiteAsync();
        await BackUpAsync(site);
        site.Subject = null;

        // Act & Assert
        site.Clock.UtcNow += TimeSpan.FromDays(100);
        await RequestDueAsync(site);
        Assert.Single(site.ListStore("backups"));

        site.Clock.UtcNow += TimeSpan.FromDays(100);
        await RequestDueAsync(site);
        Assert.Empty(site.ListStore("backups"));
        Assert.Empty(site.ListStore("content"));
        Assert.Equal(0, (await PageAsync(site)).TotalCount);
    }

    private static async Task<SiteBackupTestSite> CreateSiteAsync(Action<IServiceCollection> configureServices = null)
    {
        var site = await SiteBackupTestSite.CreateAsync(configureServices: configureServices);
        await site.ExecuteAsync("CREATE TABLE Learner (Id INTEGER PRIMARY KEY, Email TEXT);");
        site.WriteFile("Media/welcome.html", "<p>Welcome</p>");

        return site;
    }

    private static async Task BackUpAsync(SiteBackupTestSite site)
    {
        await RequestAsync(site);
        Assert.Equal((1, 0), await site.WorkAsync());
    }

    private static Task<SiteBackup> RequestAsync(SiteBackupTestSite site)
        => site.RunAsync<ISiteBackupService, SiteBackup>(service => service.RequestAsync(SiteBackupTestSite.SiteId, SiteBackupReason.Requested, "admin", TestContext.Current.CancellationToken));

    private static Task<int> RequestDueAsync(SiteBackupTestSite site)
        => site.RunAsync<ISiteBackupService, int>(service => service.RequestDueAsync(TestContext.Current.CancellationToken));

    private static Task<(IReadOnlyList<SiteBackup> Backups, int TotalCount)> PageAsync(SiteBackupTestSite site)
        => site.RunAsync<ISiteBackupService, (IReadOnlyList<SiteBackup>, int)>(service => service.PageAsync(SiteBackupTestSite.SiteId, 1, 50, TestContext.Current.CancellationToken));

    private static async Task<SiteBackupState> GetStateAsync(SiteBackupTestSite site)
        => (await site.RunAsync<ISiteBackupService, IReadOnlyDictionary<string, SiteBackupState>>(service => service.GetStatesAsync([SiteBackupTestSite.SiteId], TestContext.Current.CancellationToken)))[SiteBackupTestSite.SiteId];
}
