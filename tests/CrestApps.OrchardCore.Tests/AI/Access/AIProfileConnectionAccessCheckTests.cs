using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;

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
        // A connection on the profile is named by title, with its ID; one that is not is echoed as sent, so a guessed ID
        // tells the caller nothing.
        Assert.EndsWith(": crm.", Assert.Single(errors[McpConnectionProfileAccessCheck.ConnectionsKey]), StringComparison.Ordinal);
        Assert.EndsWith(": Partner (partner).", Assert.Single(errors[A2AConnectionProfileAccessCheck.ConnectionsKey]), StringComparison.Ordinal);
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

    [Fact]
    public async Task TheAdminProfileEditor_RefusesAnMcpConnectionTheUserMayNotAdd_AndKeepsTheStoredOnes()
    {
        // Arrange
        var refused = ProfileWith(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });
        var allowed = ProfileWith(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });
        var refusedContext = PostedFormUpdateModel.CreateContext(McpPost("crm", "erp"));
        var allowedContext = PostedFormUpdateModel.CreateContext(McpPost("crm", "erp"));

        // Act
        await CreateMcpDriver(mayManage: false).UpdateAsync(refused, refusedContext);
        await CreateMcpDriver(mayManage: true).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.Equal(["crm"], refused.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.Equal(["crm", "erp"], allowed.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds.Order());
    }

    [Fact]
    public async Task TheAdminProfileEditor_KeepingTheMcpConnections_NeedsNoPermission()
    {
        // Arrange
        var profile = ProfileWith(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });
        var context = PostedFormUpdateModel.CreateContext(McpPost("crm"));

        // Act
        await CreateMcpDriver(mayManage: false).UpdateAsync(profile, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(["crm"], profile.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds);
    }

    [Fact]
    public async Task TheAdminProfileEditor_RefusesRemovingAnA2AConnectionTheUserMayNotRemove()
    {
        // Arrange
        var refused = ProfileWith(new AIProfileA2AMetadata { ConnectionIds = ["partner"] });
        var allowed = ProfileWith(new AIProfileA2AMetadata { ConnectionIds = ["partner"] });
        var refusedContext = PostedFormUpdateModel.CreateContext(new EditProfileA2AConnectionsViewModel { A2AConnections = [new ToolEntry { ItemId = "partner", IsSelected = false }] });
        var allowedContext = PostedFormUpdateModel.CreateContext(new EditProfileA2AConnectionsViewModel { A2AConnections = [new ToolEntry { ItemId = "partner", IsSelected = false }] });

        // Act
        await CreateA2ADriver(mayManage: false).UpdateAsync(refused, refusedContext);
        await CreateA2ADriver(mayManage: true).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.Equal(["partner"], refused.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.Empty(allowed.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds);
    }

    [Fact]
    public async Task TheAdminProfileEditor_HidesTheConnectionsFromSomeoneWhoMayNotManageThem_AndKeepsThemOnSave()
    {
        // Arrange
        var profile = ProfileWith(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });
        var agentProfile = ProfileWith(new AIProfileA2AMetadata { ConnectionIds = ["partner"] });
        var context = PostedFormUpdateModel.CreateContext(new object());

        // Act: the page shows no picker, so nothing of it is posted.
        var hidden = await CreateMcpDriver(mayManage: false).EditAsync(profile, context);
        var hiddenAgents = await CreateA2ADriver(mayManage: false).EditAsync(agentProfile, context);
        var shown = await CreateMcpDriver(mayManage: true).EditAsync(profile, context);
        await CreateMcpDriver(mayManage: false).UpdateAsync(profile, context);
        await CreateA2ADriver(mayManage: false).UpdateAsync(agentProfile, context);

        // Assert
        Assert.Null(hidden);
        Assert.Null(hiddenAgents);
        Assert.NotNull(shown);
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(["crm"], profile.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds);
        Assert.Equal(["partner"], agentProfile.GetOrCreate<AIProfileA2AMetadata>().ConnectionIds);
    }

    [Fact]
    public async Task TheChatInteractionEditor_ListsAndAddsOnlyConnectionsTheUserMayUse()
    {
        // Arrange: the user may use crm; hr was attached by someone else.
        var connections = new[]
        {
            new McpConnection { ItemId = "crm", DisplayText = "CRM" },
            new McpConnection { ItemId = "erp", DisplayText = "ERP" },
            new McpConnection { ItemId = "hr", DisplayText = "HR" },
        };
        var store = new Mock<ICatalog<McpConnection>>();
        store.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(connections);
        IAIConnectionSelectionFilter[] filters = [new OnlyFilter("crm")];
        var interaction = new ChatInteraction { ItemId = "i1", McpConnectionIds = ["hr"] };
        var driver = new ChatInteractionMcpConnectionsDisplayDriver(store.Object, filters, new PassThroughStringLocalizer<ChatInteractionMcpConnectionsDisplayDriver>());

        // Act: the post claims a connection the page never listed.
        var listed = await AIConnectionPicker.GetEntriesAsync(filters, AIConnectionSelectionTypes.Mcp, connections, interaction.McpConnectionIds);
        await driver.UpdateAsync(interaction, PostedFormUpdateModel.CreateContext(new ChatInteractionMcpConnectionsViewModel
        {
            Connections = [new ToolEntry { ItemId = "crm", IsSelected = true }, new ToolEntry { ItemId = "erp", IsSelected = true }],
        }));

        // Assert
        Assert.Equal("crm", Assert.Single(listed).ItemId);
        Assert.Equal(["crm", "hr"], interaction.McpConnectionIds.Order());
    }

    private sealed class OnlyFilter(string allowedId) : IAIConnectionSelectionFilter
    {
        public string ConnectionType => AIConnectionSelectionTypes.Mcp;

        public ValueTask<IReadOnlyCollection<string>> FilterAsync(IReadOnlyCollection<string> connectionIds, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IReadOnlyCollection<string>>([.. connectionIds.Where(id => id == allowedId)]);
    }

    private static AIProfile ProfileWith<TMetadata>(TMetadata metadata)
        where TMetadata : class, new()
    {
        var profile = new AIProfile { ItemId = "p1", Name = "support" };
        profile.Put(metadata);

        return profile;
    }

    private static EditProfileMcpConnectionsViewModel McpPost(params string[] selected)
        => new()
        {
            Connections = [.. new[] { "crm", "erp" }.Select(id => new ToolEntry { ItemId = id, IsSelected = selected.Contains(id) })],
        };

    private static AIProfileMcpConnectionsDisplayDriver CreateMcpDriver(bool mayManage)
    {
        var store = new Mock<ICatalog<McpConnection>>();
        store
            .Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new McpConnection { ItemId = "crm", DisplayText = "CRM" }, new McpConnection { ItemId = "erp", DisplayText = "ERP" }]);

        return new AIProfileMcpConnectionsDisplayDriver(
            store.Object,
            new McpConnectionProfileAccessCheck(new FakeAuthorizationService((_, _) => mayManage), store.Object, new PassThroughStringLocalizer<McpConnectionProfileAccessCheck>()),
            EditorHttpContext(),
            new PassThroughStringLocalizer<AIProfileMcpConnectionsDisplayDriver>());
    }

    private static AIProfileA2AConnectionsDisplayDriver CreateA2ADriver(bool mayManage)
    {
        var store = new Mock<ICatalog<A2AConnection>>();
        store
            .Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new A2AConnection { ItemId = "partner", DisplayText = "Partner" }]);

        return new AIProfileA2AConnectionsDisplayDriver(
            store.Object,
            new A2AConnectionProfileAccessCheck(new FakeAuthorizationService((_, _) => mayManage), store.Object, new PassThroughStringLocalizer<A2AConnectionProfileAccessCheck>()),
            EditorHttpContext(),
            new PassThroughStringLocalizer<AIProfileA2AConnectionsDisplayDriver>());
    }

    private static HttpContextAccessor EditorHttpContext()
        => new() { HttpContext = new DefaultHttpContext { User = _editor } };

    private static ServiceProvider CreateServices(bool mayManage)
        => new ServiceCollection()
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => mayManage))
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton(Connections(new McpConnection { ItemId = "crm", DisplayText = "CRM" }))
            .AddSingleton(Connections(new A2AConnection { ItemId = "partner", DisplayText = "Partner" }))
            .AddScoped<IAIProfileCapabilityAccessCheck, McpConnectionProfileAccessCheck>()
            .AddScoped<IAIProfileCapabilityAccessCheck, A2AConnectionProfileAccessCheck>()
            .BuildServiceProvider();

    private static ICatalog<T> Connections<T>(params T[] connections)
        where T : CatalogItem
    {
        var catalog = new Mock<ICatalog<T>>();
        catalog
            .Setup(store => store.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => connections.Where(connection => ids.Contains(connection.ItemId)).ToArray());

        return catalog.Object;
    }
}
