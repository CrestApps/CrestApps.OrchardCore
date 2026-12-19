using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security;
using OrchardCore.Security.AuthorizationHandlers;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// Work without a person (post-session tasks, workflow AI tasks, the MCP and A2A settings keys) acts as a role an
/// administrator chose, with exactly that role's permissions, or as a visitor. Before, it acted as whoever triggered it,
/// and a settings key got the Authenticated role's permissions.
/// </summary>
public sealed class AIServiceIdentityTests
{
    internal static readonly Permission SendNotifications = new("SendNotifications", LocalizationSource.Create("Send notifications"));
    internal static readonly Permission ViewOrders = new("ViewOrders", LocalizationSource.Create("View orders"));
    internal static readonly Permission ManageOrders = new("ManageOrders", LocalizationSource.Create("Manage orders"));
    internal static readonly Permission ExportData = new("Export", LocalizationSource.Create("Export data"));
    internal static readonly Permission ManageUsers = new("ManageUsers", LocalizationSource.Create("Manage users"), isSecurityCritical: true);

    [Fact]
    public async Task ARoleIdentity_HoldsExactlyTheRolesPermissions_NotTheAuthenticatedRoles()
    {
        var authorization = CreateAuthorization();
        var notifier = AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.PostSession, "Notifier");

        Assert.True(await authorization.AuthorizeAsync(notifier, SendNotifications));
        Assert.False(await authorization.AuthorizeAsync(notifier, ManageOrders));

        // The Authenticated role grants view orders to every signed-in principal; the service identity is refused it.
        Assert.False(await authorization.AuthorizeAsync(notifier, ViewOrders));
        Assert.True(await authorization.AuthorizeAsync(SignedInUser(), ViewOrders));
    }

    [Fact]
    public async Task AKeyClientActingAsAVisitor_HoldsOnlyTheAnonymousRolesPermissions()
    {
        var authorization = CreateAuthorization();
        var keyClient = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "mcp-api-key-user")], "McpApiKey"));
        keyClient.AddIdentity(AIServiceIdentityPrincipals.CreateVisitorIdentity("MCP API Key User"));

        Assert.Equal(OrchardCoreConstants.Roles.Anonymous, AIServiceIdentityPrincipals.GetGrantingRole(keyClient));
        Assert.False(await authorization.AuthorizeAsync(keyClient, ViewOrders));
        Assert.False(await authorization.AuthorizeAsync(keyClient, SendNotifications));
        Assert.Equal(AIToolCallerTrust.Service, AIToolCaller.FromPrincipal(keyClient).Trust);
    }

    [Fact]
    public void APersonWithARoleClaim_IsNotAServiceIdentity()
    {
        var person = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AIServiceIdentityPrincipals.RoleClaimType, "Notifier")], "Identity.Application"));

        Assert.Null(AIServiceIdentityPrincipals.GetGrantingRole(person));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Notifier", "Notifier")]
    [InlineData("Administrator", null)]
    [InlineData("Owners", null)]
    [InlineData("Gone", null)]
    [InlineData("Anonymous", null)]
    public async Task TheProvider_ActsAsTheRoleTheWorkNames_UnlessTheRoleMayNotBeUsed(string roleName, string expectedRole)
    {
        var services = CreateServices();
        var provider = services.GetRequiredService<IAIServiceIdentityProvider>();
        var context = new AIServiceIdentityContext(AIServiceIdentityKind.Workflow, services);

        if (roleName is not null)
        {
            context.Properties[AIServiceIdentityPrincipals.RoleNameProperty] = roleName;
        }

        var principal = await provider.GetPrincipalAsync(context, TestContext.Current.CancellationToken);

        Assert.Equal(expectedRole, AIServiceIdentityPrincipals.GetGrantingRole(principal));

        if (expectedRole is not null)
        {
            Assert.True(AIServiceIdentity.IsServicePrincipal(principal));
            Assert.True(principal.IsInRole(expectedRole));
        }
    }

    [Fact]
    public async Task PostSessionTasks_RunAsTheProfilesRole_AndAsAVisitorByDefault()
    {
        var withRole = new AIProfile { ItemId = "p1", Name = "support" };
        withRole.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = "Notifier");
        var withoutRole = new AIProfile { ItemId = "p2", Name = "sales" };

        var services = CreateServices(withRole, withoutRole);

        var principal = await services.ResolveAIServiceIdentityAsync(
            new AIServiceIdentityContext(AIServiceIdentityKind.PostSession, services) { ProfileId = "p1" },
            TestContext.Current.CancellationToken);

        Assert.Equal("Notifier", AIServiceIdentityPrincipals.GetGrantingRole(principal));
        Assert.Null(await services.ResolveAIServiceIdentityAsync(
            new AIServiceIdentityContext(AIServiceIdentityKind.PostSession, services) { ProfileId = "p2" },
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AWorkflowTaskWithoutARole_RunsItsToolsAsAVisitor()
    {
        var services = CreateServices();

        Assert.Null(await AIServiceIdentityWorkflows.ResolveAsync(services, workflowContext: null, roleName: null, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("Notifier", AIServiceIdentityPrincipals.GetGrantingRole(
            await AIServiceIdentityWorkflows.ResolveAsync(services, workflowContext: null, roleName: "Notifier", cancellationToken: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task AnEditor_MayChooseOnlyRolesWhoseEveryPermissionTheyHold_AndNeverTheAdministratorOrSiteOwnerRoles()
    {
        var roles = CreateServices().GetRequiredService<AIServiceIdentityRoles>();

        Assert.Equal(["Authenticated", "Notifier", "Support"], await roles.GetUsableRolesAsync());

        // The editor holds send notifications and view orders, not manage settings, which the Support role holds.
        Assert.Equal(["Authenticated", "Notifier"], await roles.GetChoosableRolesAsync(Editor()));
        Assert.False(await roles.CanChooseAsync(Editor(), "Support"));
        Assert.False(await roles.CanChooseAsync(Editor(), "Administrator"));
        Assert.True(await roles.CanChooseAsync(Editor(), null));
    }

    [Fact]
    public async Task SavingTheEditor_RefusesARoleTheEditorMayNotChoose_AndKeepsOneSetBySomeoneWithMoreAccess()
    {
        var roles = CreateServices().GetRequiredService<AIServiceIdentityRoles>();

        Assert.Equal(new AIServiceIdentityRoleDecision(null, AIServiceIdentityRoleRefusal.RoleNotChoosable), await new AIServiceIdentityRoleViewModel { RoleName = "Support" }.GetRoleToSaveAsync(roles, Editor(), null));
        Assert.Equal(new AIServiceIdentityRoleDecision(null, AIServiceIdentityRoleRefusal.RoleNotChoosable), await new AIServiceIdentityRoleViewModel { RoleName = "Administrator" }.GetRoleToSaveAsync(roles, Editor(), null));
        Assert.Equal(new AIServiceIdentityRoleDecision("Notifier", AIServiceIdentityRoleRefusal.None), await new AIServiceIdentityRoleViewModel { RoleName = "Notifier" }.GetRoleToSaveAsync(roles, Editor(), null));

        // Support was set by someone with more access: saving as is keeps it, and the editor may always step down to the
        // visitor, but may not change the work that runs as it.
        Assert.Equal(new AIServiceIdentityRoleDecision("Support", AIServiceIdentityRoleRefusal.None), await new AIServiceIdentityRoleViewModel { RoleName = "Support" }.GetRoleToSaveAsync(roles, Editor(), "Support"));
        Assert.Equal(new AIServiceIdentityRoleDecision(null, AIServiceIdentityRoleRefusal.None), await new AIServiceIdentityRoleViewModel { RoleName = string.Empty }.GetRoleToSaveAsync(roles, Editor(), "Support"));
        Assert.Equal(new AIServiceIdentityRoleDecision("Support", AIServiceIdentityRoleRefusal.WorkChangedUnderRole), await new AIServiceIdentityRoleViewModel { RoleName = "Support" }.GetRoleToSaveAsync(roles, Editor(), "Support", workChanged: true));

        // A saved role that may no longer be used can be cleared by anyone.
        Assert.Equal(new AIServiceIdentityRoleDecision(null, AIServiceIdentityRoleRefusal.None), await new AIServiceIdentityRoleViewModel { RoleName = string.Empty }.GetRoleToSaveAsync(roles, Editor(), "Owners"));
    }

    [Fact]
    public async Task SavingAProfile_ClearsARoleThatMayNotBeUsed()
    {
        var services = CreateServices();
        var handler = new AIServiceIdentityProfileHandler(services, NullLogger<AIServiceIdentityProfileHandler>.Instance);
        var profile = new AIProfile { ItemId = "p1", Name = "support" };
        profile.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = "Administrator");

        await handler.ValidatingAsync(new ValidatingContext<AIProfile>(profile), TestContext.Current.CancellationToken);

        Assert.Null(profile.GetSettings<AIServiceIdentitySettings>().RoleName);
    }

    internal static IServiceProvider CreateServices(params AIProfile[] profiles)
    {
        var profileManager = new Mock<IAIProfileManager>();
        profileManager
            .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(profiles.FirstOrDefault(profile => profile.ItemId == id)));
        profileManager
            .Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IEnumerable<AIProfile>>(profiles));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<IAuthorizationHandler, AuthenticatedRoleHandler>();
        services.AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();
        services.AddSingleton(CreateRoleService());
        services.AddSingleton(CreatePermissionService());
        services.AddSingleton(profileManager.Object);
        services.AddScoped<AIServiceIdentityRoles>();
        services.AddScoped<IAIServiceIdentityRoleSource, AIProfilePostSessionRoleSource>();
        services.AddScoped<IAIServiceIdentityProvider, OrchardCoreAIServiceIdentityProvider>();

        return services.BuildServiceProvider().CreateScope().ServiceProvider;
    }

    private static IAuthorizationService CreateAuthorization()
        => CreateServices().GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal SignedInUser()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Identity.Application"));

    internal static ClaimsPrincipal Editor()
        => new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "editor"),
                new Claim(Permission.ClaimType, SendNotifications.Name),
                new Claim(Permission.ClaimType, ViewOrders.Name),
            ],
            "Identity.Application"));

    internal static IRoleService CreateRoleService()
    {
        var claims = new Dictionary<string, Claim[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Administrator"] = [],
            ["Anonymous"] = [],
            ["Authenticated"] = [new Claim(Permission.ClaimType, ViewOrders.Name)],
            ["Notifier"] = [new Claim(Permission.ClaimType, SendNotifications.Name)],
            ["Support"] = [new Claim(Permission.ClaimType, SendNotifications.Name), new Claim(Permission.ClaimType, ManageOrders.Name)],
            ["Owners"] = [new Claim(Permission.ClaimType, "SiteOwner")],
            ["UserAdmins"] = [new Claim(Permission.ClaimType, ManageUsers.Name)],
            ["Exporters"] = [new Claim(Permission.ClaimType, ExportData.Name)],
            ["KeyKeepers"] = [new Claim(Permission.ClaimType, "ManageAIApiKeys")],
        };

        var roleService = new Mock<IRoleService>();
        roleService
            .Setup(service => service.GetRolesAsync())
            .ReturnsAsync(() => claims.Keys.Select(name => (IRole)new Role { RoleName = name }).ToList());
        roleService
            .Setup(service => service.GetRoleClaimsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => claims.TryGetValue(name, out var roleClaims) ? roleClaims : []);
        roleService
            .Setup(service => service.IsAdminRoleAsync(It.IsAny<string>()))
            .Returns((string name) => new ValueTask<bool>(string.Equals(name, "Administrator", StringComparison.OrdinalIgnoreCase)));

        return roleService.Object;
    }

    internal static IPermissionService CreatePermissionService()
    {
        var permissionService = new Mock<IPermissionService>();
        permissionService
            .Setup(service => service.GetPermissionsAsync())
            .Returns(() => ValueTask.FromResult<IEnumerable<Permission>>([SendNotifications, ViewOrders, ManageOrders, ManageUsers, ExportData]));

        return permissionService.Object;
    }

    /// <summary>
    /// What Orchard Core's roles handler does for the Authenticated role: grants its permissions to any authenticated
    /// principal.
    /// </summary>
    private sealed class AuthenticatedRoleHandler : AuthorizationHandler<PermissionRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (context.User?.Identity?.IsAuthenticated == true && requirement.Permission.Name == ViewOrders.Name)
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }
}
