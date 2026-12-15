using CrestApps.OrchardCore.Core.Migrations;
using Moq;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.Tests.Core.Migrations;

/// <summary>
/// Orchard Core loads a new dependency of an enabled feature but doesn't record it as enabled, so an existing site gets
/// it turned on by a migration; a site being set up turns the whole chain on by itself.
/// </summary>
public sealed class NewFeatureDependenciesTests
{
    [Fact]
    public async Task Missing_OnAnExistingSite_IsWhatIsStillOff()
    {
        var missing = await NewFeatureDependencies.MissingAsync(Settings(TenantState.Running), Features("Marketing", "Consent"), "Email", "Consent", "Liquid");

        Assert.Equal(["Email", "Liquid"], missing);
    }

    [Fact]
    public async Task Missing_WhenEverythingIsOn_IsEmpty_SoTheMigrationIsRecorded()
    {
        var settings = Settings(TenantState.Running);
        var features = Features("Marketing", "Email", "Consent");

        Assert.Empty(await NewFeatureDependencies.MissingAsync(settings, features, "Email", "Consent"));
        Assert.True(await NewFeatureDependencies.EnableAsync(settings, features, "test-job", "Email", "Consent"));
    }

    [Fact]
    public async Task Missing_WhileANewSiteIsSetUp_IsEmpty()
    {
        Assert.Empty(await NewFeatureDependencies.MissingAsync(Settings(TenantState.Initializing), Features(), "Email"));
    }

    private static ShellSettings Settings(TenantState state)
        => new() { Name = "Default", State = state };

    private static IShellFeaturesManager Features(params string[] enabled)
    {
        var manager = new Mock<IShellFeaturesManager>();
        manager.Setup(candidate => candidate.GetEnabledFeaturesAsync())
            .ReturnsAsync(enabled.Select(id => Mock.Of<IFeatureInfo>(feature => feature.Id == id)).ToArray());

        return manager.Object;
    }
}
