using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// These modules' AI tools needed only the AI feature before 3.0.0 and now need Orchard Core AI Agent too. Each module
/// turns AI Agent on when a site is upgraded, under the features its tools needed before, so no site loses them.
/// </summary>
public sealed class AIAgentUpgradeMigrationTests
{
    private const string MigrationSuffix = "AIAgentFeatureMigrations";
    private const string StartupSuffix = "AIAgentUpgradeStartup";

    // Every module whose AI tools existed before they needed AI Agent, with the number of features that run its upgrade.
    private static readonly SortedDictionary<string, int> _modules = new(StringComparer.Ordinal)
    {
        ["CrestApps.OrchardCore.AgenticCommerce"] = 1,
        ["CrestApps.OrchardCore.Calendars"] = 1,
        ["CrestApps.OrchardCore.Dispatch"] = 1,
        ["CrestApps.OrchardCore.Invoicing"] = 1,
        ["CrestApps.OrchardCore.Learning.AI"] = 1,
        ["CrestApps.OrchardCore.NLWeb"] = 1,
        ["CrestApps.OrchardCore.Payroll"] = 1,
        ["CrestApps.OrchardCore.Scheduling"] = 1,
        ["CrestApps.OrchardCore.Seo"] = 1,
        ["CrestApps.OrchardCore.Staff"] = 1,
        ["CrestApps.OrchardCore.Surveys.AI"] = 1,
        ["CrestApps.OrchardCore.Tickets"] = 1,
        ["CrestApps.OrchardCore.Workforce"] = 1,
        ["CrestApps.OrchardCore.Workforce.ContactCenter"] = 2,
    };

    private static readonly Lazy<List<(Type Startup, Type Migration)>> _upgrades = new(FindUpgrades);

    [Fact]
    public void EveryModuleWhoseToolsNowNeedAIAgent_TurnsItOnWhenASiteIsUpgraded()
    {
        var found = new SortedDictionary<string, int>(_upgrades.Value
            .GroupBy(upgrade => upgrade.Startup.Assembly.GetName().Name)
            .ToDictionary(group => group.Key, group => group.Count()), StringComparer.Ordinal);

        Assert.Equal(_modules, found);
    }

    [Fact]
    public void EveryUpgradeMigration_IsRunByOneStartup()
    {
        var migrations = FindMigrationTypes();

        Assert.Equal(
            migrations.Select(type => type.FullName).Order(StringComparer.Ordinal),
            _upgrades.Value.Select(upgrade => upgrade.Migration.FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheUpgrade_RunsWhereTheToolsWorkedBefore_WithAIOnAndAIAgentNotRequired()
    {
        foreach (var (startup, _) in _upgrades.Value)
        {
            var required = startup.GetCustomAttributes<RequireFeaturesAttribute>(inherit: false)
                .SelectMany(attribute => attribute.RequiredFeatureNames)
                .ToArray();

            Assert.True(required.Contains(AIFeatureIds.Area), $"{startup.FullName} must need the AI feature, as the tools did.");
            Assert.False(required.Contains(AIFeatureIds.Agent), $"{startup.FullName} must not need AI Agent, which it turns on.");
        }
    }

    [Fact]
    public async Task NeedsEnabling_OnAnUpgradedSiteWithoutAIAgent_IsTrue()
    {
        // Act
        var result = await FeatureUpgradeMigrations.NeedsEnablingAsync(Settings(TenantState.Running), Features(AIFeatureIds.Area), AIFeatureIds.Agent);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task NeedsEnabling_WhenAIAgentIsAlreadyOn_IsFalse()
    {
        // Act
        var result = await FeatureUpgradeMigrations.NeedsEnablingAsync(Settings(TenantState.Running), Features(AIFeatureIds.Area, AIFeatureIds.Agent), AIFeatureIds.Agent);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task NeedsEnabling_WhileANewSiteIsSetUp_IsFalse()
    {
        // Act
        var result = await FeatureUpgradeMigrations.NeedsEnablingAsync(Settings(TenantState.Initializing), Features(AIFeatureIds.Area), AIFeatureIds.Agent);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task EnableFeature_WhileANewSiteIsSetUp_RecordsTheMigrationWithoutTurningAnythingOn()
    {
        // Arrange
        var features = new Mock<IShellFeaturesManager>();

        // Act
        var version = await FeatureUpgradeMigrations.EnableFeatureAsync(Settings(TenantState.Initializing), features.Object, AIFeatureIds.Agent);

        // Assert
        Assert.Equal(1, version);
        features.Verify(manager => manager.UpdateFeaturesAsync(It.IsAny<IEnumerable<IFeatureInfo>>(), It.IsAny<IEnumerable<IFeatureInfo>>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task EnableFeature_WhenAIAgentIsAlreadyOn_RecordsTheMigration()
    {
        // Act
        var version = await FeatureUpgradeMigrations.EnableFeatureAsync(Settings(TenantState.Running), Features(AIFeatureIds.Agent), AIFeatureIds.Agent);

        // Assert
        Assert.Equal(1, version);
    }

    private static ShellSettings Settings(TenantState state)
        => new()
        {
            Name = "Default",
            State = state,
        };

    private static IShellFeaturesManager Features(params string[] enabled)
    {
        var manager = new Mock<IShellFeaturesManager>();
        manager.Setup(candidate => candidate.GetEnabledFeaturesAsync())
            .ReturnsAsync(enabled.Select(id => Mock.Of<IFeatureInfo>(feature => feature.Id == id)).ToArray());

        return manager.Object;
    }

    private static List<(Type Startup, Type Migration)> FindUpgrades()
    {
        var upgrades = new List<(Type Startup, Type Migration)>();

        foreach (var startupType in GetTypes().Where(type => typeof(StartupBase).IsAssignableFrom(type) && type.Name.EndsWith(StartupSuffix, StringComparison.Ordinal)))
        {
            var services = new ServiceCollection();
            ((StartupBase)Activator.CreateInstance(startupType)).ConfigureServices(services);

            upgrades.AddRange(services
                .Where(descriptor => descriptor.ServiceType == typeof(IDataMigration) && descriptor.ImplementationType?.Name.EndsWith(MigrationSuffix, StringComparison.Ordinal) == true)
                .Select(descriptor => (startupType, descriptor.ImplementationType)));
        }

        return upgrades;
    }

    private static List<Type> FindMigrationTypes()
        => [.. GetTypes().Where(type => typeof(DataMigration).IsAssignableFrom(type) && type.Name.EndsWith(MigrationSuffix, StringComparison.Ordinal))];

    private static IEnumerable<Type> GetTypes()
    {
        foreach (var path in Directory.GetFiles(AppContext.BaseDirectory, "CrestApps.OrchardCore.*.dll"))
        {
            Assembly assembly;

            try
            {
                assembly = Assembly.Load(AssemblyName.GetAssemblyName(path));
            }
            catch
            {
                continue;
            }

            Type[] types;

            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = [.. ex.Types.Where(type => type is not null)];
            }

            foreach (var type in types.Where(type => type.IsClass && !type.IsAbstract))
            {
                yield return type;
            }
        }
    }
}
