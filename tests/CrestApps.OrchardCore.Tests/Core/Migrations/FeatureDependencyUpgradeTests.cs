using System.Reflection;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Teams;
using CrestApps.OrchardCore.Tickets;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Modules;
using OrchardCore.Modules.Manifest;
using FeatureAttribute = OrchardCore.Modules.Manifest.FeatureAttribute;

namespace CrestApps.OrchardCore.Tests.Core.Migrations;

/// <summary>
/// A feature that came to depend on another after it was released must turn that feature on for the sites that had it on
/// before, the way Tickets turns on Boards: Orchard Core loads the new dependency but doesn't record it as enabled, so it
/// is missing from the features page and goes away at the next feature change. Each case is a dependency added to a
/// feature that existed before: the manifest declares it, a data migration of the feature's own startup turns it on.
/// </summary>
public sealed class FeatureDependencyUpgradeTests
{
    [Theory]
    [InlineData(typeof(CrestApps.OrchardCore.Tickets.Startup), TicketsConstants.Features.Tickets, BoardsConstants.Features.Boards)]
    [InlineData(typeof(CrestApps.OrchardCore.Approvals.Startup), ApprovalsConstants.Features.Approvals, OrchardCoreFeatureIds.RateLimits)]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Suggestions.Startup), AISuggestionsConstants.Feature.Area, OrchardCoreFeatureIds.RateLimits)]
    [InlineData(typeof(CrestApps.OrchardCore.Assets.Startup), AssetsConstants.Features.Assets, AddressConstants.Feature.ModuleId)]
    [InlineData(typeof(QueuesStartup), ContactCenterConstants.Feature.Queues, ResourcesConstants.Feature.Area)]
    [InlineData(typeof(AgentEntitlementsStartup), ContactCenterConstants.Feature.AgentEntitlements, ResourcesConstants.Feature.Area)]
    [InlineData(typeof(PayrollStartup), PayrollConstants.Features.Payroll, ResourcesConstants.Feature.Area)]
    [InlineData(typeof(CrestApps.OrchardCore.Teams.Startup), TeamsConstants.Features.Teams, ResourcesConstants.Feature.Area)]
    [InlineData(typeof(FoundationStartup), CommerceConstants.Features.Foundation, ResourcesConstants.Feature.Area)]
    public void NewDependency_IsTurnedOnByAMigrationOfTheFeature(Type startupType, string featureId, string dependencyId)
    {
        // Arrange: the feature's startup and the manifest of its module.
        var assembly = startupType.Assembly;
        var declared = assembly.GetCustomAttributes<FeatureAttribute>()
            .Where(feature => feature is not ModuleAttribute)
            .Concat(assembly.GetCustomAttributes<ModuleAttribute>())
            .FirstOrDefault(feature => string.Equals(feature.Id ?? assembly.GetName().Name, featureId, StringComparison.Ordinal));
        var startupFeature = startupType.GetCustomAttribute<global::OrchardCore.Modules.FeatureAttribute>()?.FeatureName ?? assembly.GetName().Name;
        var services = new ServiceCollection();

        // Act: register the startup's services, and read the features each of its data migrations turns on.
        ((IStartup)Activator.CreateInstance(startupType)).ConfigureServices(services);

        var turnedOn = services
            .Select(service => service.ImplementationType)
            .Where(type => type is not null && typeof(IDataMigration).IsAssignableFrom(type))
            .SelectMany(FeatureIdsOf)
            .ToList();

        // Assert
        Assert.NotNull(declared);
        Assert.Contains(dependencyId, declared.Dependencies ?? []);
        Assert.Equal(featureId, startupFeature);
        Assert.Contains(dependencyId, turnedOn);
    }

    // A migration names the features it turns on in FeatureIds: an instance property of NewFeatureDependenciesMigration
    // (read without running the constructor) or, in older migrations, a static field.
    private static IEnumerable<string> FeatureIdsOf(Type migrationType)
    {
        var field = migrationType.GetField("FeatureIds", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        if (field?.GetValue(null) is IEnumerable<string> fromField)
        {
            return fromField;
        }

        var property = migrationType.GetProperty("FeatureIds", BindingFlags.Instance | BindingFlags.Public);

        if (property is not null && !migrationType.IsAbstract)
        {
            return property.GetValue(RuntimeHelpers.GetUninitializedObject(migrationType)) as IEnumerable<string> ?? [];
        }

        return [];
    }
}
