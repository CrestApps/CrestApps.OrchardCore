using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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

    [Fact]
    public void GetCaller_ReadsAKeyAsAService_AndAPersonAsAUser()
    {
        // Act & Assert
        Assert.Equal(AIToolCallerTrust.Service, AIToolCallerPrincipal.GetCaller(Principal("managed key")).Trust);
        Assert.Equal(AIToolCallerTrust.Service, AIToolCallerPrincipal.GetCaller(Principal("application")).Trust);
        Assert.Equal(AIToolCallerTrust.User, AIToolCallerPrincipal.GetCaller(Principal("user")).Trust);
        Assert.Equal(AIToolCallerTrust.Visitor, AIToolCallerPrincipal.GetCaller((ClaimsPrincipal)null).Trust);
    }

    private static ServiceProvider CreateProvider(bool holdsPermission)
    {
        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => holdsPermission && permission == _manageOrders);

        services.AddCoreAITool<TestTool>("signed_in").RequireSignedInUser();
        services.AddCoreAITool<TestTool>("policy").RequirePolicy<OrderPolicy>();
        services.AddCoreAITool<TestTool>("security").WithKind(AIToolKind.Security).RequirePolicy<OrderPolicy>();

        return services.BuildServiceProvider();
    }

    private static AIToolAccessSubject Subject(IServiceProvider provider, string name)
        => AIToolAccessSubject.ForDefinition(provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[name]);

    private static ClaimsPrincipal Principal(string caller)
        => caller switch
        {
            "user" => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Identity.Application")),
            "visitor" => new ClaimsPrincipal(new ClaimsIdentity()),
            "managed key" => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-1", Name = "Reporting", Roles = ["Editor"] }),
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
