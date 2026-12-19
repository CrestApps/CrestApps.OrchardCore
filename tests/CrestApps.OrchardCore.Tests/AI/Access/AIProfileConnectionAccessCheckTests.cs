using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The Profile Builder, the AI profiles API and the profile-writing AI tools ran the tool, instance and agent checks only:
/// an MCP or A2A connection, which hands the model every tool of an outside server or agent, could be added by anyone
/// who could save the profile.
/// </summary>
public sealed class AIProfileConnectionAccessCheckTests
{
    private static readonly ClaimsPrincipal _editor = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "editor")], "Test"));

    [Fact]
    public async Task AddingOrRemovingAConnection_NeedsThePermissionToManageThatKindOfConnection()
    {
        // Arrange
        var services = CreateServices(mayManage: false);
        var before = new AIProfile();
        before.Put(new AIProfileA2AMetadata { ConnectionIds = ["partner"] });
        var after = new AIProfile();
        after.Put(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });
        var errors = new Dictionary<string, string[]>();

        // Act
        await AIProfileCapabilityAccess.CheckOwnedCapabilitiesAsync(services, before, after, _editor, errors, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("crm", Assert.Single(errors[McpConnectionProfileAccessCheck.ConnectionsKey]), StringComparison.Ordinal);
        Assert.Contains("partner", Assert.Single(errors[A2AConnectionProfileAccessCheck.ConnectionsKey]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepingTheConnections_OrHoldingThePermission_IsAllowed()
    {
        // Arrange
        var profile = new AIProfile();
        profile.Put(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });
        var changed = new AIProfile();
        changed.Put(new AIProfileMcpMetadata { ConnectionIds = ["crm", "erp"] });
        var unchangedErrors = new Dictionary<string, string[]>();
        var managerErrors = new Dictionary<string, string[]>();

        // Act
        await AIProfileCapabilityAccess.CheckOwnedCapabilitiesAsync(CreateServices(mayManage: false), profile, profile, _editor, unchangedErrors, TestContext.Current.CancellationToken);
        await AIProfileCapabilityAccess.CheckOwnedCapabilitiesAsync(CreateServices(mayManage: true), profile, changed, _editor, managerErrors, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(unchangedErrors);
        Assert.Empty(managerErrors);
    }

    private static ServiceProvider CreateServices(bool mayManage)
        => new ServiceCollection()
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => mayManage))
            .AddScoped<IAIProfileCapabilityAccessCheck, McpConnectionProfileAccessCheck>()
            .AddScoped<IAIProfileCapabilityAccessCheck, A2AConnectionProfileAccessCheck>()
            .BuildServiceProvider();
}
