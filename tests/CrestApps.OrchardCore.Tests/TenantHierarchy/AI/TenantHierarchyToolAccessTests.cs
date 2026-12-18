using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.TenantHierarchy.AI;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy.AI;

/// <summary>
/// Who may call the child tenant tools that do two actions of the child tenants page: each action asks for its own
/// permission.
/// </summary>
public sealed class TenantHierarchyToolAccessTests
{
    private const string EntryId = "entry-north";
    private const string Create = "CreateChildTenants";
    private const string Manage = "ManageChildTenants";

    [Theory]
    [InlineData(null, Create, true)]
    [InlineData(null, Manage, false)]
    [InlineData(" ", Create, true)]
    [InlineData(" ", Manage, false)]
    [InlineData(EntryId, Create, false)]
    [InlineData(EntryId, Manage, true)]
    public async Task SavingAChildTenant_NeedsToCreateANewOne_AndToManageAnExistingOne(string entryId, string held, bool expected)
    {
        // Arrange
        var arguments = entryId is null ? new Dictionary<string, object>() : new() { ["entryId"] = entryId };

        // Act
        var decision = await DecideAsync(SaveChildTenantTool.TheName, null, arguments, held);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task SavingAChildTenant_ReadsAnEntryIdThatIsNotTextAsTheToolDoes()
    {
        // Arrange: a number is still the entry ID of an existing child tenant.
        var arguments = new Dictionary<string, object> { ["entryId"] = JsonElement.Parse("42") };

        // Act & Assert
        Assert.False((await DecideAsync(SaveChildTenantTool.TheName, null, arguments, Create)).IsAllowed);
        Assert.True((await DecideAsync(SaveChildTenantTool.TheName, null, arguments, Manage)).IsAllowed);
    }

    [Theory]
    [InlineData(ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized, Create, true)]
    [InlineData(ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized, Manage, false)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.ChangedByPlatform, Create, false)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.ChangedByPlatform, Manage, true)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.Running, Create, true)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.Running, Manage, true)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.Running, "ViewChildTenants", false)]
    public async Task DiscardingAChildTenant_NeedsThePermissionOfWhatItsStateAllows(ChildTenantStatus status, ChildTenantRuntimeState state, string held, bool expected)
    {
        // Arrange
        var info = new ChildTenantInfo { Entry = new ChildTenantEntry { EntryId = EntryId, Status = status }, State = state };

        // Act
        var decision = await DecideAsync(DiscardChildTenantTool.TheName, info, new() { ["entryId"] = EntryId }, held);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task DiscardingAChildTenant_AnswersTheSame_ForOneThatDoesNotExistAndOneTheCallerMayNotDiscard()
    {
        // Arrange
        var info = new ChildTenantInfo { Entry = new ChildTenantEntry { EntryId = EntryId, Status = ChildTenantStatus.Failed } };

        // Act
        var missing = await DecideAsync(DiscardChildTenantTool.TheName, null, new() { ["entryId"] = EntryId }, Create);
        var notAllowed = await DecideAsync(DiscardChildTenantTool.TheName, info, new() { ["entryId"] = EntryId }, Manage);

        // Assert
        Assert.False(missing.IsAllowed);
        Assert.False(notAllowed.IsAllowed);
        Assert.Equal(notAllowed.Reason, missing.Reason);
    }

    private static async Task<AIToolAccessDecision> DecideAsync(string toolName, ChildTenantInfo info, Dictionary<string, object> arguments, string held)
    {
        var broker = new Mock<ITenantHierarchyBroker>();
        broker.Setup(value => value.GetChildAsync(EntryId)).ReturnsAsync(info);

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name == held);
        services.AddSingleton(broker.Object);

        await using var provider = services.BuildServiceProvider();

        return await AIToolAccessTestServices.DecideAsync(toolName, provider, arguments);
    }
}
