using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The access rule of a tool configured as data names Orchard Core permissions, and a rule left on its default needs
/// the record's own permission, which the "any" permission of its kind implies.
/// </summary>
public sealed class OrchardCoreAIToolPermissionResolverTests
{
    [Theory]
    [InlineData(AIToolAccessResourceType.ToolInstance, "inst1", "orders", "AccessAITool_orders", "AccessAnyAITool")]
    [InlineData(AIToolAccessResourceType.AgentProfile, "agent1", "billing", "AccessAIAgent_billing", "AccessAnyAIAgent")]
    [InlineData(AIToolAccessResourceType.McpConnection, "mcp1", "GitHub", "AccessMcpConnection_mcp1", "AccessAnyMcpConnection")]
    [InlineData(AIToolAccessResourceType.A2AConnection, "a2a1", "Partner", "AccessA2AConnection_a2a1", "AccessAnyA2AConnection")]
    [InlineData(AIToolAccessResourceType.McpPrompt, "p1", "summarize", "AccessMcpPrompt_p1", "AccessAnyMcpPrompt")]
    [InlineData(AIToolAccessResourceType.McpResource, "r1", "readme", "AccessMcpResource_r1", "AccessAnyMcpResource")]
    public async Task ResolveDefaultAsync_NeedsTheRecordsOwnPermission_ImpliedByAny(
        AIToolAccessResourceType type,
        string id,
        string name,
        string expectedPermission,
        string impliedBy)
    {
        // Arrange
        var resolver = new OrchardCoreAIToolPermissionResolver(Mock.Of<IPermissionService>());

        // Act
        var check = await resolver.ResolveDefaultAsync(new AIToolAccessResource(type, id, name), TestContext.Current.CancellationToken);

        // Assert
        var requirement = Assert.IsType<PermissionRequirement>(Assert.Single(check.Requirements));
        Assert.Equal(expectedPermission, requirement.Permission.Name);
        Assert.Contains(requirement.Permission.ImpliedBy, permission => permission.Name == impliedBy);
    }

    [Fact]
    public async Task ResolveDefaultAsync_ForAnInstance_KeepsTheFunctionNameGrantsRolesHave()
    {
        // Arrange
        var resolver = new OrchardCoreAIToolPermissionResolver(Mock.Of<IPermissionService>());
        var instance = new AIToolInstance { ItemId = "inst1", Name = "Order lookup!" };

        // Act
        var check = await resolver.ResolveDefaultAsync(new AIToolAccessResource(AIToolAccessResourceType.ToolInstance, instance.ItemId, instance.Name), TestContext.Current.CancellationToken);

        // Assert
        var requirement = Assert.IsType<PermissionRequirement>(Assert.Single(check.Requirements));
        Assert.Equal(AIPermissions.CreateAIToolPermission(instance.GetFunctionName()).Name, requirement.Permission.Name);
    }

    [Fact]
    public async Task ResolveAsync_AnUnknownName_LetsNobodyIn()
    {
        // Arrange
        var resolver = new OrchardCoreAIToolPermissionResolver(Mock.Of<IPermissionService>());

        // Act & Assert
        Assert.Null(await resolver.ResolveAsync("NoSuchPermission", TestContext.Current.CancellationToken));
        Assert.Null(await resolver.ResolveAsync("  ", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResolveAsync_AKnownName_ChecksThatPermission()
    {
        // Arrange
        var manageOrders = new Permission("ManageTestOrders");
        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(service => service.FindByNameAsync("ManageTestOrders")).ReturnsAsync(manageOrders);
        var resolver = new OrchardCoreAIToolPermissionResolver(permissionService.Object);

        // Act
        var check = await resolver.ResolveAsync(" ManageTestOrders ", TestContext.Current.CancellationToken);

        // Assert
        var requirement = Assert.IsType<PermissionRequirement>(Assert.Single(check.Requirements));
        Assert.Same(manageOrders, requirement.Permission);
    }

    [Fact]
    public void AddAICoreServices_ReplacesTheResolverThatReadsPolicyNames()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddAICoreServices();

        // Assert
        var descriptor = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IAIToolPermissionResolver));
        Assert.Equal(typeof(OrchardCoreAIToolPermissionResolver), descriptor.ImplementationType);
    }

    [Fact]
    public async Task ConnectionPermissionProviders_ListAPermissionPerConnection()
    {
        // Arrange
        var mcp = new Mock<ICatalog<McpConnection>>();
        mcp.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyCollection<McpConnection>)[new McpConnection { ItemId = "mcp1", DisplayText = "GitHub" }]);
        var a2a = new Mock<ICatalog<A2AConnection>>();
        a2a.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyCollection<A2AConnection>)[new A2AConnection { ItemId = "a2a1", DisplayText = "Partner" }]);

        // Act
        var mcpPermissions = await new McpConnectionAccessPermissionsProvider(mcp.Object, NullLogger<McpConnectionAccessPermissionsProvider>.Instance).GetPermissionsAsync();
        var a2aPermissions = await new A2AConnectionAccessPermissionsProvider(a2a.Object, NullLogger<A2AConnectionAccessPermissionsProvider>.Instance).GetPermissionsAsync();

        // Assert
        Assert.Equal(["AccessAnyMcpConnection", "AccessMcpConnection_mcp1"], mcpPermissions.Select(permission => permission.Name));
        Assert.Equal(["AccessAnyA2AConnection", "AccessA2AConnection_a2a1"], a2aPermissions.Select(permission => permission.Name));
    }
}
