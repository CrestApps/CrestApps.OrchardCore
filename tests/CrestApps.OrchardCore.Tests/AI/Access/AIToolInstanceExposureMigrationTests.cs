using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Upgrading keeps the tool instances an administrator listed by name in the MCP server or WebMCP settings exposed,
/// now that each instance says so itself; instances the settings did not name stay hidden.
/// </summary>
public sealed class AIToolInstanceExposureMigrationTests
{
    [Fact]
    public async Task ExposeListedInstancesAsync_OpensOnlyTheListedInstances()
    {
        // Arrange
        var catalog = new InMemoryNamedCatalog<AIToolInstance>();
        catalog.Entries.Add(new AIToolInstance { ItemId = "1", Name = "orders" });
        catalog.Entries.Add(new AIToolInstance { ItemId = "2", Name = "refunds" });
        var services = new ServiceCollection().AddSingleton<INamedCatalog<AIToolInstance>>(catalog).BuildServiceProvider();

        // Act
        var changed = await AIToolInstanceExposureMigration.ExposeListedInstancesAsync(services, ["ORDERS", "gone", "  "], access => access.ExposeToMcp = true);

        // Assert
        Assert.Equal(1, changed);
        Assert.True(catalog.Entries[0].GetOrCreate<AIToolInstanceAccessMetadata>().ExposeToMcp);
        Assert.Equal(AIToolCallers.Default, catalog.Entries[0].GetOrCreate<AIToolInstanceAccessMetadata>().Callers);
        Assert.False(catalog.Entries[1].TryGet<AIToolInstanceAccessMetadata>(out _));
    }

    [Fact]
    public async Task ExposeListedInstancesAsync_MatchesTheFunctionNameTheSettingsListsToo()
    {
        // Arrange
        var catalog = new InMemoryNamedCatalog<AIToolInstance>();
        catalog.Entries.Add(new AIToolInstance { ItemId = "1", Name = "orders" });
        catalog.Entries.Add(new AIToolInstance { ItemId = "2", Name = "refunds" });
        var services = new ServiceCollection().AddSingleton<INamedCatalog<AIToolInstance>>(catalog).BuildServiceProvider();
        var functionName = catalog.Entries[1].GetFunctionName();

        // Act
        var changed = await AIToolInstanceExposureMigration.ExposeListedInstancesAsync(services, [functionName], access => access.ExposeToWebMcp = true);

        // Assert
        Assert.NotEqual("refunds", functionName);
        Assert.Equal(1, changed);
        Assert.True(catalog.Entries[1].GetOrCreate<AIToolInstanceAccessMetadata>().ExposeToWebMcp);
        Assert.False(catalog.Entries[0].TryGet<AIToolInstanceAccessMetadata>(out _));
    }

    [Fact]
    public async Task ExposeListedInstancesAsync_WithoutToolInstances_ChangesNothing()
    {
        // Act
        var changed = await AIToolInstanceExposureMigration.ExposeListedInstancesAsync(new ServiceCollection().BuildServiceProvider(), ["orders"], access => access.ExposeToWebMcp = true);

        // Assert
        Assert.Equal(0, changed);
    }
}
