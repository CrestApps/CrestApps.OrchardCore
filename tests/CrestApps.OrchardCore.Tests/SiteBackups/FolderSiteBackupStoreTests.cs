using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// A part of a backup is in the folder with all of its content, or not at all.
/// </summary>
public sealed class FolderSiteBackupStoreTests
{
    private const int NoSpace = 28;

    [Fact]
    public async Task AWriteThatFails_LeavesNothing_AndSaysThatTheDiskIsFull()
    {
        // Arrange
        await using var site = await SiteBackupTestSite.CreateAsync();
        var store = site.Services.GetRequiredService<ISiteBackupStore>();

        // Act
        var full = await Assert.ThrowsAsync<SiteBackupException>(() => store.WriteAsync("sites/one/part", async (stream, token) =>
        {
            await stream.WriteAsync(new byte[1000], token);

            throw new IOException("No space left on device", NoSpace);
        }, TestContext.Current.CancellationToken));
        var lost = await Assert.ThrowsAsync<SiteBackupException>(() => store.WriteAsync("sites/one/part", (_, _) => throw new IOException("Transport endpoint is not connected"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<OperationCanceledException>(() => store.WriteAsync("sites/one/part", (_, _) => throw new OperationCanceledException(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(SiteBackupErrors.DiskFull, full.Error);
        Assert.Equal(SiteBackupErrors.FolderUnavailable, lost.Error);
        Assert.Empty(Directory.GetFiles(site.Options.Folder, "*", SearchOption.AllDirectories));
        Assert.Null(await store.OpenReadAsync("sites/one/part", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhatAKilledProcessLeft_IsNotListed_AndIsDeletedADayLater()
    {
        // Arrange
        await using var site = await SiteBackupTestSite.CreateAsync();
        var store = site.Services.GetRequiredService<ISiteBackupStore>();
        await WriteAsync(store, "sites/one/whole");
        var incomplete = Path.Combine(site.Options.Folder, "sites", "one", ".incomplete-abc");
        await File.WriteAllTextAsync(incomplete, "half", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(incomplete, site.Clock.UtcNow);

        // Act & Assert
        Assert.Equal(["sites/one/whole"], await store.ListAsync("sites/one", TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken));
        await store.PurgeIncompleteAsync("sites/one", TestContext.Current.CancellationToken);
        Assert.True(File.Exists(incomplete));

        site.Clock.UtcNow += TimeSpan.FromHours(25);
        await store.PurgeIncompleteAsync("sites/one", TestContext.Current.CancellationToken);
        Assert.False(File.Exists(incomplete));
        Assert.True(File.Exists(Path.Combine(site.Options.Folder, "sites", "one", "whole")));
    }

    [Fact]
    public async Task AFolderWhoseDiskIsNotMounted_IsNotMistakenForANewOne()
    {
        // Arrange
        await using var site = await SiteBackupTestSite.CreateAsync();
        var store = site.Services.GetRequiredService<ISiteBackupStore>();

        // Act & Assert
        Assert.Null(await store.CheckAsync(hasBackups: false, TestContext.Current.CancellationToken));
        Assert.Equal(SiteBackupErrors.FolderEmpty, await store.CheckAsync(hasBackups: true, TestContext.Current.CancellationToken));

        await WriteAsync(store, "sites/one/whole");
        Assert.Null(await store.CheckAsync(hasBackups: true, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null, SiteBackupErrors.NoFolder)]
    [InlineData("backups", SiteBackupErrors.FolderUnavailable)]
    public async Task AFolderThatIsMissingOrNotAFullPath_IsRefused(string folder, string expected)
    {
        // Arrange
        await using var site = await SiteBackupTestSite.CreateAsync(options => options.Folder = folder);

        // Act & Assert
        Assert.Equal(expected, await site.Services.GetRequiredService<ISiteBackupStore>().CheckAsync(hasBackups: false, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("sites/../../outside")]
    [InlineData("/etc/outside")]
    public async Task APathThatLeadsOutOfTheFolder_IsRefused(string path)
    {
        // Arrange
        await using var site = await SiteBackupTestSite.CreateAsync();

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => WriteAsync(site.Services.GetRequiredService<ISiteBackupStore>(), path));
    }

    private static Task<long> WriteAsync(ISiteBackupStore store, string path)
        => store.WriteAsync(path, (stream, token) => stream.WriteAsync(new byte[] { 1 }, token).AsTask(), TestContext.Current.CancellationToken);
}
