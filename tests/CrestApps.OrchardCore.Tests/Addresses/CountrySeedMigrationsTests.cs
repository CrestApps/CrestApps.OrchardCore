using CrestApps.OrchardCore.Addresses.Migrations;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Tests.Addresses;

/// <summary>
/// The migration asks for the background step that seeds the countries. It keeps the name and the version it had when it
/// created them itself: Orchard Core stores both, so a site whose countries are there already never gets a second set.
/// </summary>
public sealed class CountrySeedMigrationsTests
{
    [Fact]
    public async Task CreateAsync_NewSite_AsksForTheSeedStepInsteadOfCreatingContent()
    {
        // Arrange
        var steps = new ResumableStepsDocument();
        var migrations = new CountrySeedMigrations(CheckoutMigrationTestHelper.Steps(steps));

        // Act
        var version = await migrations.CreateAsync();

        // Assert
        Assert.Equal(1, version);
        Assert.Equal("Addresses.CountrySeed", Assert.Single(steps.Pending).Key);
    }

    [Fact]
    public void Migration_SiteThatAlreadyRanIt_HasNothingLeftToRun()
    {
        // Assert
        Assert.Equal("CrestApps.OrchardCore.Addresses.Migrations.CountrySeedMigrations", typeof(CountrySeedMigrations).FullName);
        Assert.DoesNotContain(typeof(CountrySeedMigrations).GetMethods(), method => method.Name.StartsWith("UpdateFrom", StringComparison.Ordinal));
    }
}
