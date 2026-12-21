using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The access rule of a tool configured as data names Orchard Core permissions, and a rule left on its default needs
/// the record's own permission, which the "any" permission of its kind implies.
/// </summary>
public sealed class OrchardCoreAIToolPermissionResolverTests
{
    [Theory]
    [InlineData(AIToolAccessResourceType.ToolInstance, "inst1", "orders", "AccessAITool_tool_instance_orders", "AccessAnyAITool")]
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

    /// <summary>
    /// Verifies the security wiring AddAICoreServices sets up: the Orchard Core gate, every profile capability check (the
    /// agent's access rule among them), the access-change recorder and handlers, and the tool audit options read from
    /// configuration. A check that is written but never registered protects nothing.
    /// </summary>
    [Fact]
    public void AddAICoreServices_RegistersTheGateTheCapabilityChecksAndTheAccessChangeRecorder()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddAICoreServices();

        // Assert
        Type ImplementationOf(Type serviceType)
            => Assert.Single(services, descriptor => descriptor.ServiceType == serviceType).ImplementationType;

        bool Has(Type serviceType, Type implementationType)
            => services.Any(descriptor => descriptor.ServiceType == serviceType && descriptor.ImplementationType == implementationType);

        Assert.Equal(typeof(OrchardCoreAIToolAccessGate), ImplementationOf(typeof(IAIToolAccessGate)));
        Assert.True(Has(typeof(IAIProfileCapabilityAccessCheck), typeof(AIAgentAccessProfileAccessCheck)), "The agent access rule check is not registered.");
        Assert.True(Has(typeof(IAIProfileCapabilityAccessCheck), typeof(AIServiceIdentityProfileAccessCheck)), "The post-session role check is not registered.");
        Assert.True(Has(typeof(IAIProfileCapabilityAccessCheck), typeof(AIServiceIdentityWorkflowProfileAccessCheck)), "The workflow role check is not registered.");
        Assert.True(Has(typeof(ICatalogEntryHandler<AIProfile>), typeof(AIProfileAccessChangeHandler)), "Agent rule changes are not recorded.");
        Assert.True(Has(typeof(ICatalogEntryHandler<AIToolInstance>), typeof(AIToolInstanceAccessChangeHandler)), "Tool instance rule changes are not recorded.");
        Assert.True(Has(typeof(AIToolAccessChangeRecorder), typeof(AIToolAccessChangeRecorder)));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IAIToolAccessChangeSink));
        Assert.True(Has(typeof(IConfigureOptions<AIToolAuditOptions>), typeof(AIToolAuditOptionsConfiguration)), "The tool audit options are not read from configuration.");

        // Settings editors keep their changes until the action has run: without the filter, none would be recorded.
        var mvcOptions = new MvcOptions();
        using var provider = services.BuildServiceProvider();

        foreach (var configure in provider.GetServices<IConfigureOptions<MvcOptions>>())
        {
            configure.Configure(mvcOptions);
        }

        Assert.Contains(mvcOptions.Filters, filter => filter is TypeFilterAttribute type && type.ImplementationType == typeof(AIToolAccessChangeFlushFilter));
    }

    /// <summary>
    /// Verifies that LogArgumentValues is read from the tenant's CrestApps:AI:ToolAudit section.
    /// </summary>
    [Fact]
    public void AIToolAuditOptions_AreReadFromTheTenantsConfiguration()
    {
        // Arrange
        var configuration = new Mock<IShellConfiguration>();
        var section = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["CrestApps:AI:ToolAudit:LogArgumentValues"] = "true" })
            .Build();
        configuration.Setup(c => c.GetSection(It.IsAny<string>())).Returns((string key) => section.GetSection(key));
        var options = new AIToolAuditOptions();

        // Act
        new AIToolAuditOptionsConfiguration(configuration.Object).Configure(options);

        // Assert
        Assert.True(options.LogArgumentValues);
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

    [Fact]
    public async Task ConnectionPermissionProviders_ListAConnectionsOwnPermission_OnlyWhileItsRuleUsesIt()
    {
        // Arrange: "named" names a permission, "open" lets signed-in users in, and "guarded" names a permission but opens
        // a tool that deletes data to anyone, which falls back to the connection's own permission.
        var named = new McpConnection { ItemId = "named", DisplayText = "Named" };
        named.Put(new McpConnectionAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageTestOrders"] });
        var open = new McpConnection { ItemId = "open", DisplayText = "Open" };
        open.Put(new McpConnectionAccessMetadata { Callers = AIToolCallers.SignedInUsers });
        var guarded = new McpConnection { ItemId = "guarded", DisplayText = "Guarded" };
        guarded.Put(new McpConnectionAccessMetadata
        {
            Callers = AIToolCallers.Permissions,
            Permissions = ["ManageTestOrders"],
            Tools = new(StringComparer.OrdinalIgnoreCase)
            {
                ["purge"] = new AIToolConnectionAccessSettings { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Destructive },
            },
        });
        var mcp = new Mock<ICatalog<McpConnection>>();
        mcp.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyCollection<McpConnection>)[named, open, guarded]);
        var partner = new A2AConnection { ItemId = "a2a1", DisplayText = "Partner" };
        partner.Put(new A2AConnectionAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageTestOrders"] });
        var a2a = new Mock<ICatalog<A2AConnection>>();
        a2a.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyCollection<A2AConnection>)[partner]);

        // Act
        var mcpPermissions = await new McpConnectionAccessPermissionsProvider(mcp.Object, NullLogger<McpConnectionAccessPermissionsProvider>.Instance).GetPermissionsAsync();
        var a2aPermissions = await new A2AConnectionAccessPermissionsProvider(a2a.Object, NullLogger<A2AConnectionAccessPermissionsProvider>.Instance).GetPermissionsAsync();

        // Assert
        Assert.Equal(["AccessAnyMcpConnection", "AccessMcpConnection_guarded"], mcpPermissions.Select(permission => permission.Name));
        Assert.Equal(["AccessAnyA2AConnection"], a2aPermissions.Select(permission => permission.Name));
    }

    [Fact]
    public async Task ToolInstancePermissionProvider_ListsAnInstancesOwnPermission_OnlyAsTheFallbackOfItsRule()
    {
        // Arrange
        var fallback = new AIToolInstance { ItemId = "i1", Name = "fallback", Source = "docs-source" };
        var named = new AIToolInstance { ItemId = "i2", Name = "named", Source = "docs-source" };
        named.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["ManageTestOrders"] });
        var emptyNames = new AIToolInstance { ItemId = "i3", Name = "empty_names", Source = "docs-source" };
        emptyNames.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.Permissions });
        var signedIn = new AIToolInstance { ItemId = "i4", Name = "signed_in", Source = "docs-source" };
        signedIn.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.SignedInUsers });
        var catalog = new Mock<ISourceCatalog<AIToolInstance>>();
        catalog.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[] { fallback, named, emptyNames, signedIn });
        var options = new AIOptions();
        options.AddToolInstanceSource("docs-source", entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.Read });

        // Act
        var permissions = await new AIToolInstancePermissionsProvider(catalog.Object, Options.Create(options), NullLogger<AIToolInstancePermissionsProvider>.Instance).GetPermissionsAsync();

        // Assert: a rule that names no permission still falls back to the instance's own.
        var names = permissions.Select(permission => permission.Name).ToArray();
        Assert.Contains(AIPermissions.CreateAIToolPermission(fallback.GetFunctionName()).Name, names);
        Assert.Contains(AIPermissions.CreateAIToolPermission(emptyNames.GetFunctionName()).Name, names);
        Assert.DoesNotContain(AIPermissions.CreateAIToolPermission(named.GetFunctionName()).Name, names);
        Assert.DoesNotContain(AIPermissions.CreateAIToolPermission(signedIn.GetFunctionName()).Name, names);
    }
}
