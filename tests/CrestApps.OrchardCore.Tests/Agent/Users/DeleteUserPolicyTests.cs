using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.Tests.AI.Access;

namespace CrestApps.OrchardCore.Tests.Agent.Users;

/// <summary>
/// A call to delete a user that gives no user ID says so to someone who may delete users, instead of telling them that
/// they have no access.
/// </summary>
public sealed class DeleteUserPolicyTests
{
    [Fact]
    public async Task WithoutAUserId_SomeoneWhoMayDeleteUsers_IsToldThatItIsMissing()
    {
        // Arrange
        var harness = new UserRoleToolHarness();
        using var services = harness.Build();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DeleteUserTool.TheName, services, new() { ["userName"] = "jane" });
        var result = await AgentToolTestContext.InvokeCheckedAsync(new DeleteUserTool(), services, new() { ["userName"] = "jane" });

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Contains("give the userId", result, StringComparison.Ordinal);
        harness.VerifyNothingChanged();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("user-jane")]
    [InlineData("user-missing")]
    public async Task SomeoneWhoMayNotDeleteUsers_IsRefused(string userId)
    {
        // Arrange
        var harness = new UserRoleToolHarness
        {
            Authorize = (_, _) => false,
        };
        using var services = harness.Build();
        var arguments = new Dictionary<string, object> { ["userName"] = "jane" };

        if (userId is not null)
        {
            arguments["userId"] = userId;
        }

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DeleteUserTool.TheName, services, arguments);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public async Task AUserIdThatMatchesNobody_IsRefused_AlsoForSomeoneWhoMayDeleteUsers()
    {
        // Arrange
        using var services = new UserRoleToolHarness().Build();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(DeleteUserTool.TheName, services, new() { ["userId"] = "user-missing", ["userName"] = "jane" });

        // Assert
        Assert.False(decision.IsAllowed);
    }
}
