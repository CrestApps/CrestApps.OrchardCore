using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.Core.AI.A2A.Services;
using CrestApps.OrchardCore.AI.A2A.Handlers;
using CrestApps.OrchardCore.AI.Chat.Interactions.Controllers;
using CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;
using CrestApps.OrchardCore.AI.Controllers;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The save paths a review found unchecked: the Profile Builder save, the chat interaction hub's agents, and the agent
/// card's view of the caller.
/// </summary>
public sealed class AIProfileSavePathAccessTests
{
    private static readonly ClaimsPrincipal _editor = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "editor")], "Test"));

    [Fact]
    public async Task TheProfileBuilderSave_RefusesAConnectionTheUserMayNotAdd()
    {
        // Arrange
        await using var services = CreateServices(mayManage: false);
        var before = new AIProfile();
        var after = new AIProfile();
        after.Put(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });

        // Act
        var refused = await ProfileBuilderController.CheckCapabilitiesAsync(services, before, after, _editor, TestContext.Current.CancellationToken);
        var unchanged = await ProfileBuilderController.CheckCapabilitiesAsync(services, before, before, _editor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("crm", refused, StringComparison.Ordinal);
        Assert.Null(unchanged);
    }

    [Fact]
    public async Task TheAdminVersionRestore_RefusesAConnectionTheUserMayNotAdd()
    {
        // Arrange
        await using var services = CreateServices(mayManage: false);
        var profile = new AIProfile { ItemId = "p1", Name = "support" };
        var withConnection = profile.Clone();
        withConnection.Put(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });

        // Act
        var refused = await AIProfileVersionsController.CheckRestoreAsync(services, profile, withConnection, _editor, TestContext.Current.CancellationToken);
        var unchanged = await AIProfileVersionsController.CheckRestoreAsync(services, profile, profile.Clone(), _editor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("crm", refused, StringComparison.Ordinal);
        Assert.Null(unchanged);
    }

    [Fact]
    public async Task TheProfileWizard_RefusesATemplateConnectionTheUserMayNotAdd()
    {
        // Arrange: a template that attaches an MCP connection is created as a new profile, with nothing stored before.
        await using var refusedServices = CreateServices(mayManage: false);
        await using var allowedServices = CreateServices(mayManage: true);
        var fromTemplate = new AIProfile { Name = "support" };
        fromTemplate.Put(new AIProfileMcpMetadata { ConnectionIds = ["crm"] });

        // Act
        var refused = await ProfileWizardController.CheckTemplateCapabilitiesAsync(refusedServices, fromTemplate, _editor, TestContext.Current.CancellationToken);
        var allowed = await ProfileWizardController.CheckTemplateCapabilitiesAsync(allowedServices, fromTemplate, _editor, TestContext.Current.CancellationToken);
        var plain = await ProfileWizardController.CheckTemplateCapabilitiesAsync(refusedServices, new AIProfile { Name = "plain" }, _editor, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("crm", refused, StringComparison.Ordinal);
        Assert.Null(allowed);
        Assert.Null(plain);
    }

    [Fact]
    public async Task TheChatInteractionHub_ChangesOnlyTheAgentsTheUserMayUse_AndKeepsTheOthers()
    {
        // Arrange
        var agents = new[]
        {
            new AIProfile { Name = "public", Type = AIProfileType.Agent, Description = "Answers questions." },
            new AIProfile { Name = "secret", Type = AIProfileType.Agent, Description = "Moves money." },
        };

        // Each agent's own rule decides: public is open to signed-in users, secret only to holders of a permission the
        // editor doesn't hold.
        agents[0].Put(new AIAgentAccessMetadata { Callers = AIToolCallers.SignedInUsers });
        agents[1].Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["MoveMoney"] });

        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync(agents);
        await using var services = new ServiceCollection()
            .AddSingleton(profileManager.Object)
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((permission, _) => permission.Name != "MoveMoney" && permission.Name != AIPermissions.AccessAnyAIAgent.Name))
            .AddLogging()
            .AddSingleton<IUserAccessor>(new FixedUserAccessor(_editor))
            .AddScoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>()
            .BuildServiceProvider();

        // Act
        var added = await ChatInteractionHub.ApplyAgentNamesAsync(services, _editor, [], ["public", "secret"], TestContext.Current.CancellationToken);
        var kept = await ChatInteractionHub.ApplyAgentNamesAsync(services, _editor, ["secret", "public"], [], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["public"], added);
        Assert.Equal(["secret"], kept);
    }

    [Fact]
    public async Task TheAgentCard_ReadsTheCallerWithTheA2ASchemes_WhenItSendsCredentials()
    {
        // Arrange
        var keyClient = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "key")], A2AApiKeyAuthenticationDefaults.AuthenticationScheme));
        var authentication = new Mock<IAuthenticationService>();
        authentication
            .Setup(service => service.AuthenticateAsync(It.IsAny<HttpContext>(), A2AApiKeyAuthenticationDefaults.AuthenticationScheme))
            .ReturnsAsync(AuthenticateResult.Success(new AuthenticationTicket(keyClient, A2AApiKeyAuthenticationDefaults.AuthenticationScheme)));
        var requestServices = new ServiceCollection()
            .AddSingleton(authentication.Object)
            .AddSingleton(Options.Create(new A2AHostOptions { AuthenticationType = A2AHostAuthenticationType.ApiKey }))
            .BuildServiceProvider();
        var signedIn = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin")], "Identity.Application"));
        var withKey = new DefaultHttpContext { RequestServices = requestServices, User = signedIn };
        withKey.Request.Headers.Authorization = "Bearer the-key";
        var withoutKey = new DefaultHttpContext { RequestServices = requestServices, User = signedIn };

        // Act
        var keyCaller = await A2AWellKnownEndpointHandler.GetCallerAsync(withKey);
        var noKeyCaller = await A2AWellKnownEndpointHandler.GetCallerAsync(withoutKey);

        // Assert: without a key, the card is the anonymous view, as /a2a is, even for a person signed in to the site.
        Assert.Same(keyClient, keyCaller);
        Assert.False(noKeyCaller.Identity?.IsAuthenticated ?? false);
    }

    /// <summary>
    /// Verifies that the card reads the caller only with the scheme of the host's mode, as /a2a does: in API key mode an
    /// OpenID token is not a caller, and in OpenID mode a token without the permission to access the host is not either
    /// when the host requires it.
    /// </summary>
    [Theory]
    [InlineData(A2AHostAuthenticationType.ApiKey, false, false)]
    [InlineData(A2AHostAuthenticationType.OpenId, false, true)]
    [InlineData(A2AHostAuthenticationType.OpenId, true, false)]
    public async Task TheAgentCard_ReadsAnOpenIdToken_OnlyAsTheHostsModeAllows(A2AHostAuthenticationType mode, bool requireAccessPermission, bool readsTheToken)
    {
        // Arrange
        var client = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "client")], "Api"));
        var authentication = new Mock<IAuthenticationService>();
        authentication
            .Setup(service => service.AuthenticateAsync(It.IsAny<HttpContext>(), "Api"))
            .ReturnsAsync(AuthenticateResult.Success(new AuthenticationTicket(client, "Api")));
        authentication
            .Setup(service => service.AuthenticateAsync(It.IsAny<HttpContext>(), A2AApiKeyAuthenticationDefaults.AuthenticationScheme))
            .ReturnsAsync(AuthenticateResult.NoResult());
        var requestServices = new ServiceCollection()
            .AddSingleton(authentication.Object)
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => false))
            .AddSingleton(Options.Create(new A2AHostOptions { AuthenticationType = mode, RequireAccessPermission = requireAccessPermission }))
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = requestServices };
        context.Request.Headers.Authorization = "Bearer the-token";

        // Act
        var caller = await A2AWellKnownEndpointHandler.GetCallerAsync(context);

        // Assert
        Assert.Equal(readsTheToken, ReferenceEquals(client, caller));
    }

    private sealed class FixedUserAccessor : IUserAccessor
    {
        private readonly ClaimsPrincipal _user;

        public FixedUserAccessor(ClaimsPrincipal user)
        {
            _user = user;
        }

        public ClaimsPrincipal User
        {
            get => _user;
            set { }
        }
    }

    private static ServiceProvider CreateServices(bool mayManage)
    {
        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(manager => manager.GetAsync(It.IsAny<AIProfileType>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return new ServiceCollection()
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => mayManage))
            .AddSingleton(Mock.Of<IAIToolAccessEvaluator>())
            .AddSingleton(Options.Create(new AIToolDefinitionOptions()))
            .AddSingleton(profileManager.Object)
            .AddSingleton(Mock.Of<ICatalog<McpConnection>>())
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddScoped<IAIProfileCapabilityAccessCheck, McpConnectionProfileAccessCheck>()
            .BuildServiceProvider();
    }
}
