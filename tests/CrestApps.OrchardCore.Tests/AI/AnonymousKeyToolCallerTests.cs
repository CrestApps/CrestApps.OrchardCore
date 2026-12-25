using System.Security.Claims;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// Review 4 (Low, left from earlier rounds): the building blocks' tools tested <c>Identity.IsAuthenticated</c>, so a caller
/// signed in with a key that stands for no one (a browser key, the A2A host's key) used them as one shared signed-in user,
/// with the Authenticated role's rights. The access gate refuses such a key; these tests cover the tools that visitors may
/// use too, which read records with the rights of <see cref="AIToolCallerPrincipal.GetRightsHolder"/>.
/// </summary>
public sealed class AnonymousKeyToolCallerTests
{
    [Fact]
    public void TheRightsHolder_OfAVisitorKey_IsAVisitor()
    {
        // Arrange
        using var services = CreateServices(BrowserKeyCaller());

        // Assert: the key itself is authenticated, but nobody is signed in with it.
        Assert.True(AIToolCallerPrincipal.Get(services).Identity.IsAuthenticated);
        Assert.True(AIToolCallerPrincipal.IsVisitorKey(BrowserKeyCaller()));
        Assert.Null(AIToolCallerPrincipal.GetSignedIn(services));
        Assert.False(AIToolCallerPrincipal.GetRightsHolder(services).Identity.IsAuthenticated);
        Assert.False(AIToolCallerPrincipal.IsSignedInUser(services));
    }

    [Fact]
    public void TheRightsHolder_OfAUser_IsTheUser()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Identity.Application"));
        using var services = CreateServices(user);

        // Assert
        Assert.Same(user, AIToolCallerPrincipal.GetSignedIn(services));
        Assert.Same(user, AIToolCallerPrincipal.GetRightsHolder(services));
        Assert.True(AIToolCallerPrincipal.IsSignedInUser(services));
    }

    [Fact]
    public void TheRightsHolder_OfAServerKeyWithARole_IsTheKey_ButNotAPerson()
    {
        // Arrange
        var key = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Roles = ["Notifier"] }, ["Notifier"]);
        using var services = CreateServices(key);

        // Assert
        Assert.False(AIToolCallerPrincipal.IsVisitorKey(key));
        Assert.Same(key, AIToolCallerPrincipal.GetRightsHolder(services));
        Assert.False(AIToolCallerPrincipal.IsSignedInUser(services));
    }

    [Fact]
    public void AKeyWithTheAnonymousRoleNextToAnotherOne_IsNotAVisitorKey()
    {
        // Arrange
        var principal = new ClaimsPrincipal(
        [
            AIServiceIdentityPrincipals.CreateVisitorIdentity("site"),
            (ClaimsIdentity)AIServiceIdentityPrincipals.CreateRolePrincipal(default, "Notifier").Identity,
        ]);

        // Assert
        Assert.False(AIToolCallerPrincipal.IsVisitorKey(principal));
    }

    // As the AI API signs the caller of a browser key in.
    private static ClaimsPrincipal BrowserKeyCaller()
        => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "k2", Name = "Widget", Kind = AIApiKeyKind.Browser, Roles = ["Notifier"] }, ["Notifier"]);

    private static ServiceProvider CreateServices(ClaimsPrincipal caller)
        => new ServiceCollection()
            .AddCaller(caller)
            .BuildServiceProvider();
}
