using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Handlers;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// A tool that works on the caller's own data needs a user who signed in. An API key and another application are
/// authenticated too, but they are not a user.
/// </summary>
public sealed class SignedInUserAuthorizationHandlerTests
{
    public static TheoryData<string, bool> Callers => new()
    {
        { "user", true },
        { "visitor", false },
        { "managed key", false },
        { "host key", false },
        { "application", false },
        { "user token", true },
        { "service identity", false },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task OnlyASignedInUser_MeetsTheRequirement(string caller, bool expected)
    {
        // Arrange
        var user = caller switch
        {
            "user" => CreateUser(new Claim(ClaimTypes.NameIdentifier, "user-1")),
            "visitor" => new ClaimsPrincipal(new ClaimsIdentity()),
            "managed key" => AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key-1", Name = "Reporting", Roles = ["Administrator"] }, ["Administrator"]),
            "host key" => CreateUser(new Claim(ClaimTypes.NameIdentifier, "mcp-api-key-user"), new Claim(AIApiKeys.HostKeyClaimType, "mcp-api-key-user")),
            "application" => CreateUser(new Claim("oc:entyp", "application")),
            "user token" => CreateUser(new Claim("oc:entyp", "user")),
            "service identity" => AIServiceIdentity.CreatePrincipal("post-session", [new Claim(ClaimTypes.Role, "Editor")]),
            _ => throw new ArgumentOutOfRangeException(nameof(caller)),
        };
        var context = new AuthorizationHandlerContext([SignedInUserRequirement.Instance], user, resource: null);

        // Act
        await new SignedInUserAuthorizationHandler().HandleAsync(context);

        // Assert
        Assert.Equal(expected, context.HasSucceeded);
    }

    private static ClaimsPrincipal CreateUser(params Claim[] claims)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }
}
