using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// Restores real child tenants of a real parent.
/// </summary>
public sealed class SiteRestoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData(ChildDatabaseStrategy.DatabasePerChild)]
    [InlineData(ChildDatabaseStrategy.SchemaPerChild)]
    public async Task ASite_IsRestoredWithItsKeys_AndTheOtherSiteGoesOn(ChildDatabaseStrategy? strategy)
    {
        // Arrange
        Assert.SkipWhen(strategy is not null && TestDatabase.PostgreSqlConnectionString is null, $"Set {TestDatabase.PostgreSqlConnectionVariable} to restore a site on PostgreSQL.");
        await using var host = await SiteBackupsHost.StartAsync(strategy is null ? null : TestDatabase.PostgreSqlConnectionString, strategy ?? default);
        var site = await host.CreateSiteAsync("harbor");
        var other = await host.CreateSiteAsync("quarry");
        var secret = await host.ProtectAsync(site.TenantName, "a secret");
        await host.RenameAsync(site.TenantName, "Before");
        await host.RenameAsync(other.TenantName, "Quarry");
        var backup = await host.BackUpAsync(site.EntryId);
        await host.RenameAsync(site.TenantName, "After");
        var otherVersion = host.Host.GetSettings(other.TenantName).VersionId;

        // Act
        var restore = await host.RestoreAsync(new SiteRestoreRequest { SiteId = site.EntryId, Kind = SiteRestoreKind.Backup, BackupId = backup.ItemId });

        // Assert
        Assert.True(restore.IsComplete, $"{restore.Error} {restore.LastError}");
        Assert.Null(restore.Error);
        Assert.Equal(backup.TakenUtc, restore.RestorePointUtc);
        Assert.Equal("Before", await host.GetNameAsync(site.TenantName));
        Assert.Equal("a secret", await UnprotectAsync(host, site.TenantName, secret));
        Assert.Equal("Quarry", await host.GetNameAsync(other.TenantName));
        Assert.Equal(otherVersion, host.Host.GetSettings(other.TenantName).VersionId);

        // It does nothing by itself until a person says so, and the other site does.
        Assert.False(await host.WorksByItselfAsync(site.TenantName));
        Assert.True(await host.WorksByItselfAsync(other.TenantName));
        var held = await host.GetStateAsync(site.EntryId);
        Assert.Equal(backup.TakenUtc, held.HeldSinceUtc);
        Assert.Null(await host.Host.InTenantAsync(SiteBackupsHost.Parent, services => services.GetRequiredService<ISiteRestoreTarget>().ReleaseAsync(site.EntryId, cancellationToken: Token)));
        Assert.True(await host.WorksByItselfAsync(site.TenantName));

        // What it was before can come back, and then be removed.
        var kept = Assert.Single(held.Kept);
        var back = await host.RestoreAsync(new SiteRestoreRequest { SiteId = site.EntryId, Kind = SiteRestoreKind.Previous, PlaceId = kept.PlaceId });
        Assert.True(back.IsComplete, $"{back.Error} {back.LastError}");
        Assert.Equal("After", await host.GetNameAsync(site.TenantName));
        Assert.Equal("a secret", await UnprotectAsync(host, site.TenantName, secret));
        var left = Assert.Single((await host.GetStateAsync(site.EntryId)).Kept);
        Assert.Null(await host.Host.InTenantAsync(SiteBackupsHost.Parent, services => services.GetRequiredService<ISiteRestoreTarget>().RemoveKeptAsync(site.EntryId, left.PlaceId, Token)));
        Assert.Empty((await host.GetStateAsync(site.EntryId)).Kept);
        Assert.Empty(ListPlaces(host, site));
        Assert.Equal("After", await host.GetNameAsync(site.TenantName));
    }

    [Fact]
    public async Task ADrill_LeavesTheSiteAsItWas()
    {
        // Arrange
        await using var host = await SiteBackupsHost.StartAsync();
        var site = await host.CreateSiteAsync("harbor");
        var backup = await host.BackUpAsync(site.EntryId);
        var version = host.Host.GetSettings(site.TenantName).VersionId;

        // Act
        var drill = await host.RestoreAsync(new SiteRestoreRequest { SiteId = site.EntryId, Kind = SiteRestoreKind.Drill, BackupId = backup.ItemId });

        // Assert
        Assert.True(drill.IsComplete, $"{drill.Error} {drill.LastError}");
        Assert.Equal(version, host.Host.GetSettings(site.TenantName).VersionId);
        Assert.Empty(ListPlaces(host, site));
        Assert.Empty((await host.GetStateAsync(site.EntryId)).Kept);
    }

    [Fact]
    public async Task ABackupThatWasCutOff_IsRefused_AndTheSiteGoesOn()
    {
        // Arrange
        await using var host = await SiteBackupsHost.StartAsync();
        var site = await host.CreateSiteAsync("harbor");
        await host.RenameAsync(site.TenantName, "Before");
        var backup = await host.BackUpAsync(site.EntryId);
        await host.RenameAsync(site.TenantName, "After");
        var largest = new DirectoryInfo(host.StoreFolder).EnumerateFiles("*", SearchOption.AllDirectories).MaxBy(file => file.Length);

        await using (var content = largest.Open(FileMode.Open))
        {
            content.SetLength(content.Length - 100);
        }

        // Act
        var restore = await host.RestoreAsync(new SiteRestoreRequest { SiteId = site.EntryId, Kind = SiteRestoreKind.Backup, BackupId = backup.ItemId });

        // Assert
        Assert.Equal(SiteBackupErrors.BackupDamaged, restore.Error);
        Assert.False(restore.IsOpen);
        Assert.Equal("After", await host.GetNameAsync(site.TenantName));
        Assert.Empty(ListPlaces(host, site));
        Assert.Null((await host.GetStateAsync(site.EntryId)).HeldSinceUtc);
    }

    private static Task<string> UnprotectAsync(SiteBackupsHost host, string tenant, string value)
        => host.Host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Test").Unprotect(value)));

    private static string[] ListPlaces(SiteBackupsHost host, ChildTenantEntry site)
    {
        var folder = Path.Combine(host.Host.ContentRootPath, "App_Data", "SitePlaces", site.TenantName);

        return Directory.Exists(folder) ? Directory.GetDirectories(folder) : [];
    }
}
