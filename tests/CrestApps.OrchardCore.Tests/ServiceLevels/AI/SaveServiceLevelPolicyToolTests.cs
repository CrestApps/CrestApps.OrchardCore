using System.Text.Json;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.AI;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.ServiceLevels.AI;

/// <summary>
/// <c>saveServiceLevelPolicy</c> on a real database: editing a policy changes the stored one and never adds a second
/// policy with the same id.
/// </summary>
public sealed class SaveServiceLevelPolicyToolTests
{
    [Fact]
    public async Task EditingAPolicy_ChangesTheStoredOne_AndKeepsWhatWasLeftOut()
    {
        // Arrange
        await using var harness = await ServiceLevelAIToolHarness.CreateAsync();
        harness.Caller.SignIn(ServiceLevelsPermissions.ManageServiceLevelPolicies.Name);

        // Act
        var result = await harness.Harness.RunAsync(services => AgentToolTestContext.InvokeAsync(new SaveServiceLevelPolicyTool(), services, new()
        {
            ["id"] = ServiceLevelAIToolHarness.PolicyId,
            ["warningPercent"] = JsonElement.Parse("65"),
        }));

        // Assert
        Assert.StartsWith("{", result);
        var policies = await harness.Harness.RunAsync(async services => (await services.GetRequiredService<IServiceLevelPolicyManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList(), commit: false);
        var policy = Assert.Single(policies);
        Assert.Equal(ServiceLevelAIToolHarness.PolicyId, policy.ItemId);
        Assert.Equal(65, policy.WarningPercent);
        Assert.Equal("Standard", policy.Name);
        Assert.Equal(60, Assert.Single(policy.Targets).Minutes);
    }
}
