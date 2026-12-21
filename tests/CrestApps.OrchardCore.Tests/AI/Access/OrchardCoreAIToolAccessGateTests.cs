using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Orchard Core's access gate tells an API key, a host key and an OpenID application from a signed-in person: they are
/// services, so a tool for signed-in users refuses them and only the permissions they hold count.
/// </summary>
public sealed class OrchardCoreAIToolAccessGateTests
{
    private static readonly Permission _manageOrders = new("ManageTestGateOrders");

    public static TheoryData<string, bool> Callers => new()
    {
        { "user", true },
        { "visitor", false },
        { "managed key", false },
        { "host key", false },
        { "application", false },
        { "service identity", false },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task AToolForSignedInUsers_IsOfferedAndRunsOnlyForAPerson(string caller, bool expected)
    {
        // Arrange
        using var provider = CreateProvider(holdsPermission: true);
        var gate = new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance);
        var subject = Subject(provider, "signed_in");
        var principal = Principal(caller);
        var arguments = new AIFunctionArguments { Services = provider };

        // Act
        var offered = await gate.CanOfferAsync(subject, AIToolCaller.FromPrincipal(principal), TestContext.Current.CancellationToken);
        var called = await gate.CanCallAsync(subject, AIToolCaller.FromPrincipal(principal), arguments, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, offered);
        Assert.Equal(expected, called.IsAllowed);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task APermissionPolicyTool_IsOfferedToAKey_ThatHoldsThePermission(bool holdsPermission, bool expected)
    {
        // Arrange
        using var provider = CreateProvider(holdsPermission);
        var gate = new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance);

        // Act
        var offered = await gate.CanOfferAsync(Subject(provider, "policy"), AIToolCaller.FromPrincipal(Principal("managed key")), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, offered);
    }

    [Theory]
    [InlineData("role identity", false)]
    [InlineData("managed key", false)]
    [InlineData("application", false)]
    [InlineData("user", true)]
    public async Task ASecurityTool_IsNeverOfferedOrRunForAService_WhateverItHolds(string caller, bool expected)
    {
        // Arrange: every caller holds the tool's permission; keys and applications are read as services before the
        // security rule is applied, as the AI service identity is.
        using var provider = CreateProvider(holdsPermission: true);
        var gate = new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance);
        var subject = Subject(provider, "security");
        var principal = caller == "role identity"
            ? CrestApps.OrchardCore.AI.Core.ServiceIdentity.AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.PostSession, "Support")
            : Principal(caller);
        var arguments = new AIFunctionArguments { Services = provider };

        // Act
        var offered = await gate.CanOfferAsync(subject, AIToolCaller.FromPrincipal(principal), TestContext.Current.CancellationToken);
        var called = await gate.CanCallAsync(subject, AIToolCaller.FromPrincipal(principal), arguments, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, offered);
        Assert.Equal(expected, called.IsAllowed);
    }

    [Theory]
    [InlineData("client-1", "client-1", AIToolCallerTrust.Service)]
    [InlineData("user-1", "client-1", AIToolCallerTrust.User)]
    public void AClientCredentialsToken_FromAnotherServer_IsAService(string subject, string clientId, AIToolCallerTrust expected)
    {
        // A client credentials token from an authorization server that does not mark applications names the client as
        // its subject (RFC 9068).
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject), new Claim("client_id", clientId)], "Bearer"));

        Assert.Equal(expected, AIToolCallerPrincipal.GetCaller(principal).Trust);
    }

    public static TheoryData<string, Claim[], AIToolCallerTrust> ProviderTokens => new()
    {
        // Microsoft Entra ID: an app-only token says idtyp=app when the app registration turns that optional claim on.
        { "Entra app, idtyp", [new Claim("sub", "sp-object"), new Claim("azp", "client-1"), new Claim("idtyp", "app")], AIToolCallerTrust.Service },
        { "Entra app, mapped idtyp", [new Claim("sub", "sp-object"), new Claim("http://schemas.microsoft.com/identity/claims/identitytype", "app")], AIToolCallerTrust.Service },
        { "Azure AD B2C user, sub is oid", [new Claim("sub", "6f1c0d4e-0000-4000-8000-000000000001"), new Claim("oid", "6f1c0d4e-0000-4000-8000-000000000001"), new Claim("azp", "client-1")], AIToolCallerTrust.User },
        { "Entra user", [new Claim("sub", "pairwise-user"), new Claim("oid", "user-object"), new Claim("azp", "client-1"), new Claim("idtyp", "user")], AIToolCallerTrust.User },

        // Without idtyp, an Entra ID app-only token carries no delegated scopes, with or without app roles; a delegated
        // token always has scp.
        { "Entra app v2, no idtyp, no app roles", [new Claim("sub", "sp-object"), new Claim("oid", "sp-object"), new Claim("azp", "client-1"), new Claim("tid", "tenant-1")], AIToolCallerTrust.Service },
        { "Entra app v1, no idtyp, no app roles", [new Claim("sub", "sp-object"), new Claim("appid", "client-1"), new Claim("tid", "tenant-1")], AIToolCallerTrust.Service },
        { "Entra delegated user, no app roles", [new Claim("sub", "pairwise-user"), new Claim("oid", "user-object"), new Claim("azp", "client-1"), new Claim("tid", "tenant-1"), new Claim("scp", "Orders.Read")], AIToolCallerTrust.User },

        // Okta names the client in cid; a client credentials token's subject is the client ID, a user's is their login.
        { "Okta app", [new Claim("sub", "0oa-client"), new Claim("cid", "0oa-client")], AIToolCallerTrust.Service },
        { "Okta user", [new Claim("sub", "ana@example.com"), new Claim("uid", "00u-user"), new Claim("cid", "0oa-client")], AIToolCallerTrust.User },
        { "Entra app v2, no idtyp", [new Claim("sub", "sp-object"), new Claim("oid", "sp-object"), new Claim("azp", "client-1"), new Claim("tid", "tenant-1"), new Claim("roles", "Orders.Read.All")], AIToolCallerTrust.Service },
        { "Entra app v1, no idtyp", [new Claim("sub", "sp-object"), new Claim("appid", "client-1"), new Claim("tid", "tenant-1"), new Claim("roles", "Orders.Read.All")], AIToolCallerTrust.Service },
        { "Entra app, mapped claims", [new Claim(ClaimTypes.NameIdentifier, "sp-object"), new Claim("appid", "client-1"), new Claim("http://schemas.microsoft.com/identity/claims/tenantid", "tenant-1"), new Claim(ClaimTypes.Role, "Orders.Read.All")], AIToolCallerTrust.Service },
        { "Entra delegated user with app roles", [new Claim("sub", "pairwise-user"), new Claim("oid", "user-object"), new Claim("azp", "client-1"), new Claim("tid", "tenant-1"), new Claim("roles", "Orders.Admin"), new Claim("scp", "Orders.Read")], AIToolCallerTrust.User },
        { "Entra delegated user, mapped scope", [new Claim("sub", "pairwise-user"), new Claim("azp", "client-1"), new Claim("tid", "tenant-1"), new Claim(ClaimTypes.Role, "Orders.Admin"), new Claim("http://schemas.microsoft.com/identity/claims/scope", "Orders.Read")], AIToolCallerTrust.User },

        // Keycloak: a client credentials token signs in the client's service account, "service-account-<client_id>".
        { "Keycloak service account", [new Claim("sub", "0b7c6f1e-0000-4000-8000-000000000002"), new Claim("azp", "client-1"), new Claim("preferred_username", "service-account-client-1")], AIToolCallerTrust.Service },
        { "Keycloak user", [new Claim("sub", "0b7c6f1e-0000-4000-8000-000000000003"), new Claim("azp", "client-1"), new Claim("preferred_username", "alice")], AIToolCallerTrust.User },

        // Auth0: a client credentials token says gty=client-credentials, and its subject is "<client_id>@clients".
        { "Auth0 app, gty", [new Claim("sub", "client-1@clients"), new Claim("gty", "client-credentials")], AIToolCallerTrust.Service },
        { "Auth0 app, sub", [new Claim("sub", "client-1@clients"), new Claim("azp", "client-1")], AIToolCallerTrust.Service },
        { "Auth0 user", [new Claim("sub", "auth0|user-1"), new Claim("azp", "client-1"), new Claim("gty", "password")], AIToolCallerTrust.User },
        { "Auth0 other client's subject", [new Claim("sub", "client-2@clients"), new Claim("azp", "client-1")], AIToolCallerTrust.User },
    };

    [Theory]
    [MemberData(nameof(ProviderTokens))]
    public void AnAppOnlyToken_FromEntraIdKeycloakOrAuth0_IsAService(string token, Claim[] claims, AIToolCallerTrust expected)
    {
        // Arrange
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));

        // Act and Assert
        Assert.True(expected == AIToolCallerPrincipal.GetCaller(principal).Trust, token);
    }

    [Fact]
    public void GetCaller_ReadsAKeyAsAService_AndAPersonAsAUser()
    {
        // Act & Assert
        Assert.Equal(AIToolCallerTrust.Service, AIToolCallerPrincipal.GetCaller(Principal("managed key")).Trust);
        Assert.Equal(AIToolCallerTrust.Service, AIToolCallerPrincipal.GetCaller(Principal("application")).Trust);
        Assert.Equal(AIToolCallerTrust.User, AIToolCallerPrincipal.GetCaller(Principal("user")).Trust);
        Assert.Equal(AIToolCallerTrust.Visitor, AIToolCallerPrincipal.GetCaller((ClaimsPrincipal)null).Trust);
    }

    /// <summary>
    /// Verifies that a key or a service acting as a visitor is held to the visitor's floor for a destructive tool, even
    /// when the permission it needs is one it holds (as the Anonymous role's): only a caller acting as a role is offered it.
    /// </summary>
    [Theory]
    [InlineData("user", true)]
    [InlineData("key with a role", true)]
    [InlineData("role identity", true)]
    [InlineData("key with no usable role", false)]
    [InlineData("browser key", false)]
    [InlineData("host key", false)]
    [InlineData("service identity", false)]
    public async Task ADestructiveTool_IsNeverOfferedOrRunForAKeyOrServiceActingAsAVisitor(string caller, bool expected)
    {
        // Arrange: every caller holds the tool's permission.
        using var provider = CreateProvider(holdsPermission: true);
        var gate = new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance);
        var subject = Subject(provider, "destructive");
        var principal = caller switch
        {
            "key with a role" => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-1", Name = "Reporting", Roles = ["Editor"] }, ["Editor"]),
            "key with no usable role" => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-2", Name = "Reporting", Roles = ["Administrator"] }, []),
            "browser key" => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-3", Name = "Widget", Kind = AIApiKeyKind.Browser, Roles = ["Editor"] }, ["Editor"]),
            "role identity" => CrestApps.OrchardCore.AI.Core.ServiceIdentity.AIServiceIdentityPrincipals.CreateRolePrincipal(AIServiceIdentityKind.PostSession, "Support"),
            _ => Principal(caller),
        };
        var arguments = new AIFunctionArguments { Services = provider };

        // Act
        var offered = await gate.CanOfferAsync(subject, AIToolCaller.FromPrincipal(principal), TestContext.Current.CancellationToken);
        var called = await gate.CanCallAsync(subject, AIToolCaller.FromPrincipal(principal), arguments, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, offered);

        if (!expected)
        {
            Assert.False(called.IsAllowed);
        }
    }

    /// <summary>
    /// Verifies that a copy of an earlier version of an agent is never offered or called as an agent, even when it is open
    /// to anyone, while the agent it was copied from is.
    /// </summary>
    [Fact]
    public async Task AVersionCopy_IsNeverOfferedOrCalledAsAnAgent_EvenWhenOpenToAnyone()
    {
        // Arrange
        var agent = new AIProfile { ItemId = "agent-1", Name = "support", Type = AIProfileType.Agent };
        agent.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Anyone });
        var copy = new AIProfile { ItemId = "copy-1", Name = "support-v3", Type = AIProfileType.Agent };
        copy.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Anyone });
        copy.Put(new AIProfileVersionCopy { SourceProfileId = "agent-1", Version = 3 });
        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(x => x.FindByIdAsync("agent-1", It.IsAny<CancellationToken>())).ReturnsAsync(agent);
        profiles.Setup(x => x.FindByIdAsync("copy-1", It.IsAny<CancellationToken>())).ReturnsAsync(copy);
        var services = AgentToolTestContext.CreateServices(authorize: (_, _) => false);
        services.AddSingleton(profiles.Object);
        using var provider = services.BuildServiceProvider();
        var gate = new OrchardCoreAIToolAccessGate(provider, NullLogger<DefaultAIToolAccessGate>.Instance);
        var caller = AIToolCaller.FromPrincipal(Principal("user"));
        var arguments = new AIFunctionArguments { Services = provider };

        // Act
        var agentOffered = await gate.CanOfferAsync(AIToolAccessSubject.ForAgentProfile(agent), caller, TestContext.Current.CancellationToken);
        var copyOffered = await gate.CanOfferAsync(AIToolAccessSubject.ForAgentProfile(copy), caller, TestContext.Current.CancellationToken);
        var copyCalled = await gate.CanCallAsync(AIToolAccessSubject.ForAgentProfile(copy), caller, arguments, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(agentOffered);
        Assert.False(copyOffered);
        Assert.False(copyCalled.IsAllowed);
    }

    private static ServiceProvider CreateProvider(bool holdsPermission)
    {
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => holdsPermission && permission == _manageOrders);

        services.AddCoreAITool<TestTool>("signed_in").RequireSignedInUser();
        services.AddCoreAITool<TestTool>("policy").RequirePolicy<OrderPolicy>();
        services.AddCoreAITool<TestTool>("security").WithKind(AIToolKind.Security).RequirePolicy<OrderPolicy>();
        services.AddCoreAITool<TestTool>("destructive").WithKind(AIToolKind.Destructive).RequirePolicy<OrderPolicy>();

        return services.BuildServiceProvider();
    }

    private static AIToolAccessSubject Subject(IServiceProvider provider, string name)
        => AIToolAccessSubject.ForDefinition(provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[name]);

    private static ClaimsPrincipal Principal(string caller)
        => caller switch
        {
            "user" => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Identity.Application")),
            "visitor" => new ClaimsPrincipal(new ClaimsIdentity()),
            "managed key" => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-1", Name = "Reporting", Roles = ["Editor"] }, ["Editor"]),
            "host key" => new ClaimsPrincipal(new ClaimsIdentity([new Claim(AIApiKeys.HostKeyClaimType, "mcp")], "McpApiKey")),
            "application" => new ClaimsPrincipal(new ClaimsIdentity([new Claim("oc:entyp", "application")], "OpenIddict.Validation.AspNetCore")),
            "service identity" => AIServiceIdentity.CreatePrincipal("post-session"),
            _ => throw new ArgumentOutOfRangeException(nameof(caller)),
        };

    private sealed class OrderPolicy : AIToolPermissionPolicy
    {
        public OrderPolicy(IAuthorizationService authorizationService)
            : base(authorizationService)
        {
        }

        public override Permission Permission => _manageOrders;

        public override ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(AIToolAccessDecision.Allow());
    }

    private sealed class TestTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>("ran");
    }
}
