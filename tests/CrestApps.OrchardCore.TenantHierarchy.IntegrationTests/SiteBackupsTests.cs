using CrestApps.OrchardCore.SiteBackups;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.TenantHierarchy.IntegrationTests;

/// <summary>
/// Backs up real child tenants of a real parent.
/// </summary>
public sealed class SiteBackupsTests
{
    [Fact]
    public async Task ASite_IsBackedUpWithItsKeys_AndWithoutTheSecretsOfItsSettings()
    {
        // Arrange
        await using var host = await SiteBackupsHost.StartAsync();
        var site = await host.CreateSiteAsync("harbor");
        await host.ProtectAsync(site.TenantName, "a secret");

        // Act
        var backup = await host.BackUpAsync(site.EntryId);
        var manifest = await host.ReadAsync(backup);

        // Assert
        Assert.Equal(SiteBackupsConstants.DatabaseProviders.Sqlite, manifest.Database.Provider);
        AssertWhole(manifest, site);
    }

    [Theory]
    [InlineData(ChildDatabaseStrategy.DatabasePerChild)]
    [InlineData(ChildDatabaseStrategy.SchemaPerChild)]
    public async Task ASiteOnPostgreSql_IsBackedUp_WithTheToolsOfItsServer(ChildDatabaseStrategy strategy)
    {
        // Arrange
        Assert.SkipWhen(TestDatabase.PostgreSqlConnectionString is null, $"Set {TestDatabase.PostgreSqlConnectionVariable} to back up a site on PostgreSQL.");
        await using var host = await SiteBackupsHost.StartAsync(TestDatabase.PostgreSqlConnectionString, strategy);
        var site = await host.CreateSiteAsync("harbor");
        await host.ProtectAsync(site.TenantName, "a secret");

        // Act
        var manifest = await host.ReadAsync(await host.BackUpAsync(site.EntryId));

        // Assert
        Assert.Equal(SiteBackupsConstants.DatabaseProviders.PostgreSql, manifest.Database.Provider);
        Assert.StartsWith("pg_dump-", manifest.Database.Format, StringComparison.Ordinal);
        Assert.Equal(strategy == ChildDatabaseStrategy.SchemaPerChild, !string.IsNullOrEmpty(manifest.Database.Schema));
        AssertWhole(manifest, site);
    }

    private static void AssertWhole(SiteBackupManifest manifest, ChildTenantEntry site)
    {
        Assert.True(manifest.HasDataProtectionKeys);
        Assert.True(manifest.Database.Rows["Document"] > 0);
        Assert.Empty(manifest.MissingFiles);
        Assert.Equal(site.TenantName, manifest.TenantName);
        Assert.DoesNotContain(manifest.Settings, setting => setting.Key.Contains("ConnectionString", StringComparison.OrdinalIgnoreCase) || setting.Value.Contains("Password", StringComparison.OrdinalIgnoreCase));
    }
}
