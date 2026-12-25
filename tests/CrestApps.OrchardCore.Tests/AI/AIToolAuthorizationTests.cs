using System.Security.Claims;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// SEC-A3 step 1: the tools a profile may use were filtered by permission only when the editor was drawn, so a posted
/// key the editor couldn't see was saved; and the tenant and recipe tools ran with system authority for whoever drove
/// the chat. Posted keys are now filtered on save, and those tools declare who may call them.
/// </summary>
public sealed class AIToolAuthorizationTests
{
    [Fact]
    public void Merge_DropsAPostedToolTheEditorMayNotUse()
        => Assert.Equal(
            ["search"],
            AIToolPicker.Merge(
                posted: ["importOrchardCoreRecipe", "search"],
                saved: [],
                pickable: ["search"],
                known: ["importOrchardCoreRecipe", "search"]));

    [Fact]
    public void Merge_KeepsAToolAlreadyOnTheProfileThatTheEditorCantSee()
        => Assert.Equal(
            ["importOrchardCoreRecipe", "search"],
            AIToolPicker.Merge(
                posted: ["search"],
                saved: ["importOrchardCoreRecipe"],
                pickable: ["search"],
                known: ["importOrchardCoreRecipe", "search"]).Order());

    [Fact]
    public void Merge_LetsTheEditorRemoveAToolTheyMayUse()
        => Assert.Empty(AIToolPicker.Merge(posted: [], saved: ["search"], pickable: ["search"], known: ["search"]));

    [Theory]
    [InlineData(CreateTenantTool.TheName)]
    [InlineData(ImportOrchardTool.TheName)]
    [InlineData(ExecuteStartupRecipesTool.TheName)]
    public async Task ASiteChangingTool_IsRefusedWithoutItsPermission_AndToAVisitor(string toolName)
    {
        // Arrange: nothing that creates a tenant or runs a recipe is registered.
        using var withoutPermission = new ServiceCollection()
            .AddCaller(AuthorizedCallerServiceCollectionExtensions.SignedInUser())
            .AddSingleton(Authorization(AuthorizationResult.Failed()))
            .BuildServiceProvider();
        using var visitor = new ServiceCollection()
            .AddCaller(new ClaimsPrincipal(new ClaimsIdentity()))
            .AddSingleton(Authorization(AuthorizationResult.Success()))
            .BuildServiceProvider();

        // Act
        var refused = await AIToolAccessTestServices.DecideAsync(toolName, withoutPermission);
        var refusedVisitor = await AIToolAccessTestServices.DecideAsync(toolName, visitor);

        // Assert
        Assert.False(refused.IsAllowed);
        Assert.False(refusedVisitor.IsAllowed);
    }

    private static IAuthorizationService Authorization(AuthorizationResult result)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(result);

        return authorization.Object;
    }
}
