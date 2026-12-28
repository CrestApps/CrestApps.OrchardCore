using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Builds the services an agent picker asks: Orchard Core's access gate, which decides by each agent's own "Who may use
/// it" rule, and an authorization service. An agent saved without a rule needs its own permission
/// (<c>AccessAIAgent_{name}</c>).
/// </summary>
internal static class AgentGateTestServices
{
    /// <summary>
    /// Creates the services of a user who holds the own permission of the named agents, and nothing else.
    /// </summary>
    public static IServiceProvider ForAgents(params string[] usable)
        => Create(new FakeAuthorizationService((permission, _) =>
            usable.Any(name => string.Equals(permission.Name, AIPermissions.CreateAIAgentPermission(name).Name, StringComparison.OrdinalIgnoreCase))));

    /// <summary>
    /// Creates the services with an authorization service and the permissions the site knows, which a rule may name.
    /// </summary>
    public static IServiceProvider ForUser(ClaimsPrincipal user, params string[] usable)
        => Create(user, new FakeAuthorizationService((permission, _) =>
            usable.Any(name => string.Equals(permission.Name, AIPermissions.CreateAIAgentPermission(name).Name, StringComparison.OrdinalIgnoreCase))));

    public static IServiceProvider Create(IAuthorizationService authorization, params Permission[] known)
        => Create(null, authorization, known);

    public static IServiceProvider Create(ClaimsPrincipal user, IAuthorizationService authorization, params Permission[] known)
    {
        var permissionService = new Mock<IPermissionService>();
        permissionService
            .Setup(service => service.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => known.FirstOrDefault(permission => string.Equals(permission.Name, name, StringComparison.OrdinalIgnoreCase)));
        permissionService.Setup(service => service.GetPermissionsAsync()).ReturnsAsync(known);

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(authorization)
            .AddSingleton(permissionService.Object)
            .AddSingleton<IUserAccessor>(new UserAccessor(new HttpContextAccessor { HttpContext = user is null ? null : new DefaultHttpContext { User = user } }))
            .AddScoped<IAIToolPermissionResolver, OrchardCoreAIToolPermissionResolver>()
            .AddScoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>()
            .BuildServiceProvider()
            .CreateScope()
            .ServiceProvider;
    }
}
