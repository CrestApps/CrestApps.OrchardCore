using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// Content the AI creates is owned by the tool's caller only when that caller is the person of the request: work that
/// runs as a service identity or a visitor, such as a post-session task a staff member's click started, never makes
/// that staff member the owner.
/// </summary>
public sealed class CreateOrUpdateContentOwnerTests
{
    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Identity.Application"));

    [Fact]
    public void ThePersonOfTheRequest_OwnsWhatTheyCreate()
        => Assert.True(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(_staff), _staff));

    [Fact]
    public void AServiceIdentityOrAVisitor_NeverMakesTheStaffMemberTheOwner()
    {
        Assert.False(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(AIServiceIdentity.CreatePrincipal("post-session")), _staff));
        Assert.False(CreateOrUpdateContentTool.IsTheRequestsPerson(AIToolCaller.FromPrincipal(null), _staff));
    }
}
