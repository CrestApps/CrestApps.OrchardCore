using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Handlers;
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
    internal static readonly Permission ViewCatalog = new("ViewCatalog", LocalizationSource.Create("View the catalog"));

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

        // What visitors may do, the role identity may do too: it never holds less than a visitor.
        Assert.True(await authorization.AuthorizeAsync(notifier, ViewCatalog));
    }

    /// <summary>
    /// Verifies that the handler of a record can grant a role identity a record permission named in the options when
    /// the role holds the record's own permission: a permission over all profiles is granted for a profile the role may
    /// query. Every other permission a handler would grant is refused: one granted to anyone signed in, one the
    /// Authenticated role grants, and any for a key client acting as a visitor.
    /// </summary>
    [Fact]
    public async Task ARoleIdentity_GetsAResourcesPermission_ThroughTheHandlerForThatResource()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<IAuthorizationHandler, AuthenticatedRoleHandler>();
        services.AddScoped<IAuthorizationHandler, ProfileResourceHandler>();
        services.AddScoped<IAuthorizationHandler, SignedInHandler>();
        services.AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();
        services.Configure<AIServiceIdentityOptions>(options => options.RecordPermissions[ProfileResourceHandler.QueryAnyProfile.Name] = record => ProfileResourceHandler.QueryProfile((string)record));

        var roleClaims = new Dictionary<string, Claim[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Anonymous"] = [],
            ["Authenticated"] = [new Claim(Permission.ClaimType, ViewOrders.Name)],
            ["SalesQueriers"] = [new Claim(Permission.ClaimType, ProfileResourceHandler.QueryProfile("sales").Name)],
        };
        var roleService = new Mock<IRoleService>();
        roleService
            .Setup(service => service.GetRoleClaimsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => roleClaims.TryGetValue(name, out var claims) ? claims : []);
        services.AddSingleton(roleService.Object);

        var authorization = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IAuthorizationService>();
        var querier = AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.Workflow, "SalesQueriers");

        Assert.True((await authorization.AuthorizeAsync(querier, "sales", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);
        Assert.False((await authorization.AuthorizeAsync(querier, "billing", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);
        Assert.False(await authorization.AuthorizeAsync(querier, ViewOrders));

        // A handler that grants a permission to anyone signed in, with or without a record, grants a service identity
        // nothing: the permission is not one a record's handler decides by the record's own permission.
        Assert.False(await authorization.AuthorizeAsync(querier, SignedInHandler.OpenToSignedIn));
        Assert.False((await authorization.AuthorizeAsync(querier, "sales", new PermissionRequirement(SignedInHandler.OpenToSignedIn))).Succeeded);

        var keyClient = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "key-client")], "McpApiKey"));
        keyClient.AddIdentity(AIServiceIdentityPrincipals.CreateVisitorIdentity("Key client"));

        Assert.False((await authorization.AuthorizeAsync(keyClient, "sales", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);

        // A settings key or an API key acting as the role gets the record's permission too: its key identity carries no
        // role and no permission.
        var settingsKey = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "a2a-key"), new Claim(AIApiKeys.HostKeyClaimType, "a2a-key")], "A2AApiKey"));
        settingsKey.AddIdentities(querier.Identities);
        var apiKey = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "k1", Kind = AIApiKeyKind.Server, Roles = ["SalesQueriers"] }, ["SalesQueriers"]);

        Assert.True((await authorization.AuthorizeAsync(settingsKey, "sales", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);
        Assert.True((await authorization.AuthorizeAsync(apiKey, "sales", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);
        Assert.False((await authorization.AuthorizeAsync(apiKey, "billing", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);

        // A key identity that carries a role claim of its own is not a bare key identity, so it gets no exception.
        var roleCarryingKey = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AIApiKeys.HostKeyClaimType, "a2a-key"), new Claim(ClaimTypes.Role, "Editor")], "A2AApiKey"));
        roleCarryingKey.AddIdentities(querier.Identities);

        Assert.False((await authorization.AuthorizeAsync(roleCarryingKey, "sales", new PermissionRequirement(ProfileResourceHandler.QueryAnyProfile))).Succeeded);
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
        services.AddOptions<AIServiceIdentityOptions>();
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
            ["Anonymous"] = [new Claim(Permission.ClaimType, ViewCatalog.Name)],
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
            .Returns(() => ValueTask.FromResult<IEnumerable<Permission>>([SendNotifications, ViewOrders, ManageOrders, ManageUsers, ExportData, ViewCatalog]));

        return permissionService.Object;
    }

    /// <summary>
    /// Grants a permission to any authenticated principal, as a page handler that opens a page to every customer does.
    /// </summary>
    /// <summary>
    /// Verifies that a record permission the Authenticated role holds is still refused to a service identity when it is
    /// checked for one record: only the role's own grants decide, so Orchard Core's roles handler can never hand a service
    /// the Authenticated role's permission through a record.
    /// </summary>
    [Fact]
    public async Task ARecordPermissionTheAuthenticatedRoleHolds_IsRefusedToARoleIdentity_ForARecord()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<IAuthorizationHandler, AuthenticatedRoleHandler>();
        services.AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();
        services.Configure<AIServiceIdentityOptions>(options => options.RecordPermissions[ViewOrders.Name] = record => new Permission($"ViewOrder_{record}"));
        services.AddSingleton(CreateRoleService());

        var authorization = services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IAuthorizationService>();
        var notifier = AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.Workflow, "Notifier");

        // Act
        var forRecord = await authorization.AuthorizeAsync(notifier, "order-1", new PermissionRequirement(ViewOrders));
        var withoutRecord = await authorization.AuthorizeAsync(notifier, ViewOrders);
        var person = await authorization.AuthorizeAsync(SignedInUser(), "order-1", new PermissionRequirement(ViewOrders));

        // Assert
        Assert.False(forRecord.Succeeded);
        Assert.False(withoutRecord);
        Assert.True(person.Succeeded);
    }

    /// <summary>
    /// Verifies that a browser key chats with the profile it names, and with no other, when the Authenticated role holds
    /// the permission to query every profile.
    /// </summary>
    [Theory]
    [InlineData("p1", true)]
    [InlineData("p2", false)]
    public async Task ABrowserKey_ReachesOnlyItsOwnProfile_WhenSignedInUsersMayQueryEveryProfile(string profileId, bool expected)
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<IAuthorizationHandler, AIApiKeyProfileAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();
        services.AddOptions<AIServiceIdentityOptions>();
        services.Configure<AIServiceIdentityOptions>(options => options.RecordPermissions[AIPermissions.QueryAnyAIProfile.Name] = AIProfileAuthorizationHandler.GetOwnPermission);
        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRoleClaimsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string role, CancellationToken _) => role == "Authenticated" ? [new Claim(Permission.ClaimType, AIPermissions.QueryAnyAIProfile.Name)] : []);
        services.AddSingleton(roles.Object);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var key = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "k1", Kind = AIApiKeyKind.Browser, AllowedProfileIds = ["p1"] }, []);

        // Act
        var result = await scope.ServiceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(key, new AIProfile { ItemId = profileId }, new PermissionRequirement(AIPermissions.QueryAnyAIProfile));

        // Assert
        Assert.Equal(expected, result.Succeeded);
    }

    /// <summary>
    /// Verifies that a server key or a settings key whose role holds one record's own permission may use that record and
    /// no other, when the Authenticated role holds the permission over every record.
    /// </summary>
    /// <param name="anyPermission">The permission over every record.</param>
    /// <param name="ownPermission">The record's own permission, which the role holds.</param>
    /// <param name="record">The record asked for.</param>
    /// <param name="expected">Whether the key may use it.</param>
    [Theory]
    [InlineData("QueryAnyAIProfile", "QueryAIProfile_p1", "p1", true)]
    [InlineData("QueryAnyAIProfile", "QueryAIProfile_p1", "p2", false)]
    [InlineData("AccessAIAgent", "AccessAIAgent_p1", "p1", true)]
    [InlineData("AccessAIAgent", "AccessAIAgent_p1", "p2", false)]
    [InlineData("AccessAITool", "AccessAITool_p1", "p1", true)]
    [InlineData("AccessAITool", "AccessAITool_p1", "p2", false)]
    public async Task AKeyActingAsARole_ReachesOnlyTheRecordsOfItsRole_WhenSignedInUsersMayUseEveryRecord(string anyPermission, string ownPermission, string record, bool expected)
    {
        // Arrange
        Permission[] permissions = [AIPermissions.QueryAnyAIProfile, AIPermissions.AccessAIAgent, AIPermissions.AccessAITool];
        var any = permissions.Single(permission => permission.Name == anyPermission);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddScoped<IAuthorizationHandler>(_ => new BaseRoleHandler(anyPermission));
        services.AddScoped<IAuthorizationHandler, AIProfileAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, AIAgentAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, AIToolAuthorizationHandler>();
        services.AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();
        services.Configure<AIServiceIdentityOptions>(options =>
        {
            options.RecordPermissions[AIPermissions.QueryAnyAIProfile.Name] = AIProfileAuthorizationHandler.GetOwnPermission;
            options.RecordPermissions[AIPermissions.AccessAIAgent.Name] = AIAgentAuthorizationHandler.GetOwnPermission;
            options.RecordPermissions[AIPermissions.AccessAITool.Name] = AIToolAuthorizationHandler.GetOwnPermission;
        });
        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRoleClaimsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string role, CancellationToken _) => role switch
            {
                "Authenticated" => [new Claim(Permission.ClaimType, anyPermission)],
                "Partner" => [new Claim(Permission.ClaimType, ownPermission)],
                _ => [],
            });
        services.AddSingleton(roles.Object);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var serverKey = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "k1", Kind = AIApiKeyKind.Server, Roles = ["Partner"] }, ["Partner"]);
        var settingsKey = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AIApiKeys.HostKeyClaimType, "mcp-key")], "McpApiKey"));
        settingsKey.AddIdentities(AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.Workflow, "Partner").Identities);

        // Act
        var byServerKey = await authorization.AuthorizeAsync(serverKey, record, new PermissionRequirement(any));
        var bySettingsKey = await authorization.AuthorizeAsync(settingsKey, record, new PermissionRequirement(any));
        var byPerson = await authorization.AuthorizeAsync(SignedInUser(), record, new PermissionRequirement(any));
        var everyRecord = await authorization.AuthorizeAsync(serverKey, any);

        // Assert
        Assert.Equal(expected, byServerKey.Succeeded);
        Assert.Equal(expected, bySettingsKey.Succeeded);
        Assert.True(byPerson.Succeeded);
        Assert.False(everyRecord);
    }

    /// <summary>
    /// Verifies that the AI services say what each record's own permission is, for the permissions over every record that
    /// have one.
    /// </summary>
    [Fact]
    public void TheRecordPermissions_NameEachRecordsOwnPermission()
    {
        // Arrange
        var agent = new AIProfile { Name = "helper" };

        // Act and Assert
        Assert.Equal("QueryAIProfile_helper", AIProfileAuthorizationHandler.GetOwnPermission(agent).Name);
        Assert.Equal("AccessAIAgent_helper", AIAgentAuthorizationHandler.GetOwnPermission(agent).Name);
        Assert.Equal("AccessAITool_search", AIToolAuthorizationHandler.GetOwnPermission("search").Name);
        Assert.Null(AIProfileAuthorizationHandler.GetOwnPermission(new object()));
        Assert.Null(AIAgentAuthorizationHandler.GetOwnPermission(new object()));
        Assert.Null(AIToolAuthorizationHandler.GetOwnPermission(new object()));
        Assert.Null(AIProfileAuthorizationHandler.GetOwnPermission(null));
    }

    /// <summary>
    /// What Orchard Core's roles handler does when the Authenticated role holds a permission.
    /// </summary>
    private sealed class BaseRoleHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly string _permissionName;

        public BaseRoleHandler(string permissionName)
        {
            _permissionName = permissionName;
        }

        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (context.User?.Identity?.IsAuthenticated == true && requirement.Permission.Name == _permissionName)
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class SignedInHandler : AuthorizationHandler<PermissionRequirement>
    {
        public static readonly Permission OpenToSignedIn = new("OpenToSignedIn", LocalizationSource.Create("Open to signed-in users"));

        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (requirement.Permission.Name == OpenToSignedIn.Name && context.User.Identity?.IsAuthenticated == true)
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Grants the permission over all profiles for a profile when the principal holds that profile's own permission, as
    /// the AI profile handler does: it asks the authorization service again for the profile's permission.
    /// </summary>
    private sealed class ProfileResourceHandler : AuthorizationHandler<PermissionRequirement, string>
    {
        public static readonly Permission QueryAnyProfile = new("QueryAnyProfile", LocalizationSource.Create("Query any profile"));

        private readonly IServiceProvider _services;

        public ProfileResourceHandler(IServiceProvider services)
        {
            _services = services;
        }

        public static Permission QueryProfile(string name)
            => new($"QueryProfile_{name}", LocalizationSource.Create("Query a profile"), [QueryAnyProfile]);

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement, string resource)
        {
            if (requirement.Permission.Name != QueryAnyProfile.Name)
            {
                return;
            }

            if (await _services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, QueryProfile(resource)))
            {
                context.Succeed(requirement);
            }
        }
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
