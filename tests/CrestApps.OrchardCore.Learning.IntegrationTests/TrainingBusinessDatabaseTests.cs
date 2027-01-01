using System.Net;
using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.Testing;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The Training business recipe on each database server a real site can run on.
/// </summary>
public sealed class TrainingBusinessDatabaseTests
{
    /// <summary>
    /// The site on the two database servers a real site can run on. Skipped where no server is set.
    /// </summary>
    /// <param name="database">The database.</param>
    [Theory]
    [InlineData(TestDatabaseKind.PostgreSql)]
    [InlineData(TestDatabaseKind.SqlServer)]
    public async Task TheSite_IsSetUp_OnADatabaseServer(TestDatabaseKind database)
    {
        Assert.SkipUnless(TestDatabase.IsAvailable(database), $"No {database} server is set.");

        // Arrange
        await using var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(TrainingBusinessSetupTests).Assembly,
            Name = "training-business",
            Database = database,
        });

        // Act
        await host.SetupTenantAsync(ShellSettings.DefaultShellName, LearningBusinessConstants.Recipes.TrainingBusiness);
        var (registered, recorded) = await host.InTenantAsync(ShellSettings.DefaultShellName, TrainingBusinessSetupTests.ReadMigrationsAsync);
        using var owner = await host.CreateClientAsync(userName: TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        var home = await TrainingBusinessSetupTests.GetAsync(owner, "");
        var catalog = await TrainingBusinessSetupTests.GetAsync(owner, "learning/catalog");
        var guide = await TrainingBusinessSetupTests.GetAsync(owner, "Admin/commerce/setup");

        // Assert
        Assert.Empty(registered.Except(recorded, StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.OK, home.Status);
        Assert.Contains("Our courses", home.Html);
        Assert.Equal(HttpStatusCode.OK, catalog.Status);
        Assert.Equal(HttpStatusCode.OK, guide.Status);
    }
}
