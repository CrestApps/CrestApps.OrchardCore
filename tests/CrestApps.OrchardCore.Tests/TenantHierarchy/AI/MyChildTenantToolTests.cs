using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.AI;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy.AI;

/// <summary>
/// The self-service child tenant tools act only for the signed-in user: <c>listMyChildTenants</c> lists what the tenant
/// switcher lists (running child tenants granted to the user or their roles, favorites first) and needs Enter child
/// tenants; <c>endMyChildTenantSessions</c> ends the user's own open sessions, as Sign Out Everywhere does, and nobody
/// else's.
/// </summary>
public sealed class MyChildTenantToolTests
{
    [Fact]
    public async Task Tools_RefuseACallerWhoIsNotSignedIn()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        using var provider = harness.Build(signedIn: false);
        var services = WithIssuer(harness, provider);

        // Act
        var list = await AgentToolTestContext.InvokeAsync(new ListMyChildTenantsTool(), services, []);
        var end = await AgentToolTestContext.InvokeAsync(new EndMyChildTenantSessionsTool(), services, []);

        // Assert
        Assert.Equal(TenantHierarchyAIToolBase.NotAllowedMessage, list);
        Assert.Equal(TenantHierarchyAIToolBase.NotAllowedMessage, end);
    }

    [Fact]
    public async Task ListMyChildTenants_RefusesACallerWhoMayNotEnterChildTenants()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        using var provider = harness.Build(authorize: (permission, _) => permission.Name != TenantHierarchyPermissions.EnterChildTenants.Name);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListMyChildTenantsTool(), WithIssuer(harness, provider), []);

        // Assert
        Assert.Equal(TenantHierarchyAIToolBase.NotAllowedMessage, result);
    }

    [Fact]
    public async Task ListMyChildTenants_ListsTheRunningChildTenantsTheUsersRolesMayEnter_FavoritesFirst()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("alpha");
        var beta = await harness.AddChildAsync("beta");
        await harness.AddChildAsync("gamma", state: ChildTenantRuntimeState.Suspended);
        var preferences = new TenantSwitcherPreferenceStore(harness.Session);
        await preferences.ToggleFavoriteAsync(AgentToolTestContext.UserId, beta.EntryId);
        await harness.Session.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var provider = harness.Build();

        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListMyChildTenantsTool(), WithIssuer(harness, provider), []));

        // Assert
        var children = result.GetProperty("childTenants").EnumerateArray().ToArray();
        Assert.Equal(new[] { "entry-beta", "entry-alpha" }, children.Select(child => child.GetProperty("entryId").GetString()));
        Assert.True(children[0].GetProperty("favorite").GetBoolean());
        Assert.EndsWith("/delegated-access/open/entry-beta", children[0].GetProperty("openPath").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndMyChildTenantSessions_EndsOnlyTheCallersOpenSessions()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var alpha = await harness.AddChildAsync("alpha");
        var sessions = new DelegatedAccessSessionStore(harness.Session);
        await sessions.SaveAsync(Session("mine-1", alpha.EntryId, AgentToolTestContext.UserId));
        await sessions.SaveAsync(Session("mine-2", alpha.EntryId, AgentToolTestContext.UserId));
        await sessions.SaveAsync(Session("theirs", alpha.EntryId, "user-2"));
        await harness.Session.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var provider = harness.Build();

        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new EndMyChildTenantSessionsTool(), WithIssuer(harness, provider), []));
        await harness.Session.SaveChangesAsync(TestContext.Current.CancellationToken);
        var again = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new EndMyChildTenantSessionsTool(), WithIssuer(harness, provider), []));

        // Assert
        Assert.Equal(2, result.GetProperty("ended").GetInt32());
        Assert.Empty(await sessions.ListOpenByUserAsync(AgentToolTestContext.UserId));
        Assert.Single(await sessions.ListOpenByUserAsync("user-2"));
        Assert.Equal(0, again.GetProperty("ended").GetInt32());
    }

    [Fact]
    public void SelfServiceStartup_RegistersBothTools_ForTheParentFeature()
    {
        // Act
        var services = new ServiceCollection();
        new ParentSelfServiceAIToolsStartup(new PassThroughStringLocalizer<ParentSelfServiceAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var feature = typeof(ParentSelfServiceAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), false).Cast<FeatureAttribute>().Single();
        var required = typeof(ParentSelfServiceAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Equal(2, tools.Count);
        Assert.Equal("List My Child Tenants", tools[ListMyChildTenantsTool.TheName].Title);
        Assert.Equal("End My Child Tenant Sessions", tools[EndMyChildTenantSessionsTool.TheName].Title);
        Assert.All(tools.Values, tool => Assert.True(tool.IsSelectable()));
        Assert.Equal(TenantHierarchyConstants.Features.Parent, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    private static DelegatedAccessSession Session(string hash, string entryId, string userId)
        => new()
        {
            SessionHash = hash,
            ChildEntryId = entryId,
            ChildTenantId = "tenant-" + entryId,
            ParentUserId = userId,
            ParentUserName = userId,
            ParentSessionId = "sign-in-" + userId,
            CreatedUtc = new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc),
            LastSeenUtc = new DateTime(2026, 11, 18, 11, 30, 0, DateTimeKind.Utc),
        };

    // The harness's services, with the issuer and the switcher preferences the tools read, and a parent user in the
    // Administrator role (the default grant lets that role enter every child tenant).
    private static IServiceProvider WithIssuer(ParentToolHarness harness, ServiceProvider provider)
    {
        var user = new User { UserId = AgentToolTestContext.UserId, UserName = AgentToolTestContext.UserName, IsEnabled = true, RoleNames = ["Administrator"] };
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.FindByIdAsync(AgentToolTestContext.UserId)).ReturnsAsync(user);

        var issuer = ActivatorUtilities.CreateInstance<DelegatedAccessIssuer>(provider, new DelegatedAccessCodeStore(harness.Session), userManager.Object);

        return new ToolServices(provider, issuer, new TenantSwitcherPreferenceStore(harness.Session));
    }

    private sealed class ToolServices : IServiceProvider
    {
        private readonly IServiceProvider _inner;
        private readonly DelegatedAccessIssuer _issuer;
        private readonly TenantSwitcherPreferenceStore _preferences;

        public ToolServices(IServiceProvider inner, DelegatedAccessIssuer issuer, TenantSwitcherPreferenceStore preferences)
        {
            _inner = inner;
            _issuer = issuer;
            _preferences = preferences;
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(DelegatedAccessIssuer) ? _issuer
                : serviceType == typeof(TenantSwitcherPreferenceStore) ? _preferences
                : _inner.GetService(serviceType);
    }
}
