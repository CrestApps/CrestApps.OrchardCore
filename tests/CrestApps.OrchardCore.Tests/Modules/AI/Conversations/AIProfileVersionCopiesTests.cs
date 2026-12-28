using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

public sealed class AIProfileVersionCopiesTests
{
    [Fact]
    public async Task GetOrCreateAsync_ReturnsTheProfileItselfForItsCurrentVersion()
    {
        // Arrange
        var (copies, _, source) = Create(currentVersion: 4);

        // Act
        var profile = await copies.GetOrCreateAsync(source.ItemId, 4, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(source, profile);
    }

    [Fact]
    public async Task GetOrCreateAsync_CopiesAnEarlierVersionOnce_MarkedWithItsSource()
    {
        // Arrange
        var (copies, created, source) = Create(currentVersion: 4);

        // Act
        var first = await copies.GetOrCreateAsync(source.ItemId, 3, TestContext.Current.CancellationToken);
        var second = await copies.GetOrCreateAsync(source.ItemId, 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(created);
        Assert.Same(first, second);
        Assert.Equal("support-v3", first.Name);
        Assert.Equal("Old instructions", first.WelcomeMessage);
        Assert.True(first.TryGet<AIProfileVersionCopy>(out var marker));
        Assert.Equal(source.ItemId, marker.SourceProfileId);
        Assert.Equal(3, marker.Version);
        Assert.Contains("version 3", first.DisplayText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetOrCreateAsync_ReturnsNothingForAVersionThatDoesNotExist()
    {
        // Arrange
        var (copies, created, source) = Create(currentVersion: 4);

        // Act
        var profile = await copies.GetOrCreateAsync(source.ItemId, 9, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(profile);
        Assert.Empty(created);
    }

    /// <summary>
    /// Verifies that a copy of an earlier agent version that was looser than the agent is now takes the agent's current
    /// rule and role, is only on demand, and is never offered or exposed.
    /// </summary>
    [Fact]
    public async Task GetOrCreateAsync_ACopyOfALooserVersion_TakesTheCurrentRuleAndRole_AndIsNeverExposed()
    {
        // Arrange
        var (copies, _, source) = Create(currentVersion: 4, oldSnapshot =>
        {
            oldSnapshot.Type = AIProfileType.Agent;
            oldSnapshot.Put(new AgentMetadata { Availability = AgentAvailability.AlwaysAvailable });
            oldSnapshot.Properties["aiAgentAccessMetadata"] = JsonNode.Parse("{\"Callers\":\"Anyone\"}");
            oldSnapshot.WithSettings(new AIServiceIdentitySettings { RoleName = "Old role" });
        });
        source.Type = AIProfileType.Agent;
        source.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["SupportStaff"] });
        source.WithSettings(new AIServiceIdentitySettings { RoleName = "Current role" });

        // Act
        var copy = await copies.GetOrCreateAsync(source.ItemId, 3, TestContext.Current.CancellationToken);

        // Assert
        var stored = AISourceCatalogApi.AsStored(copy);
        Assert.True(stored.TryGet<AIAgentAccessMetadata>(out var rule));
        Assert.Equal(AIToolCallers.Permissions, rule.Callers);
        Assert.Equal(["SupportStaff"], rule.Permissions);
        Assert.Equal("Current role", stored.GetSettings<AIServiceIdentitySettings>().RoleName);
        Assert.Equal(AgentAvailability.OnDemand, stored.GetOrCreate<AgentMetadata>().Availability);
        Assert.True(AIProfileVersionCopy.IsCopy(copy));
        Assert.False(A2AExposedAgents.IsExposed(new A2AHostSettings { ExposeAllAgents = true }, copy));
        Assert.False(await AIAgentPicking.MayPickAsync(new ServiceCollection().BuildServiceProvider(), new ClaimsPrincipal(new ClaimsIdentity("test")), copy, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that a copy of a version with an open rule, when the agent has no rule now, keeps none: it falls back to
    /// its own permission, which no role holds, so it is closed.
    /// </summary>
    [Fact]
    public async Task GetOrCreateAsync_ACopyWhenTheAgentHasNoRule_KeepsNone()
    {
        // Arrange
        var (copies, _, source) = Create(currentVersion: 4, oldSnapshot =>
        {
            oldSnapshot.Type = AIProfileType.Agent;
            oldSnapshot.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Anyone });
        });
        source.Type = AIProfileType.Agent;

        // Act
        var copy = await copies.GetOrCreateAsync(source.ItemId, 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(AISourceCatalogApi.AsStored(copy).TryGet<AIAgentAccessMetadata>(out _));
    }

    /// <summary>
    /// Verifies that a copy made before the agent was tightened takes the agent's rule, role and approvals as they are now
    /// the next time it is used, and is saved.
    /// </summary>
    [Fact]
    public async Task GetOrCreateAsync_ACopyMadeBefore_TakesTheCurrentAccessWhenReused()
    {
        // Arrange
        var updated = new List<AIProfile>();
        var (copies, created, source) = Create(currentVersion: 4, oldSnapshot => oldSnapshot.Type = AIProfileType.Agent, updated);
        source.Type = AIProfileType.Agent;
        var copy = await copies.GetOrCreateAsync(source.ItemId, 3, TestContext.Current.CancellationToken);
        copy.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Anyone });
        copy.Put(new AgentMetadata { Availability = AgentAvailability.AlwaysAvailable });
        var runsUnasked = new AIToolApprovalSettings();
        runsUnasked.SetRunAllWithoutAsking(true);
        copy.WithSettings(runsUnasked);
        source.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["SupportStaff"] });
        source.WithSettings(new AIServiceIdentitySettings { RoleName = "Current role" });
        source.WithSettings(new AIToolApprovalSettings());

        // Act
        var reused = await copies.GetOrCreateAsync(source.ItemId, 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(copy, reused);
        Assert.Single(created);
        var stored = AISourceCatalogApi.AsStored(reused);
        Assert.True(stored.TryGet<AIAgentAccessMetadata>(out var rule));
        Assert.Equal(AIToolCallers.Permissions, rule.Callers);
        Assert.Equal("Current role", stored.GetSettings<AIServiceIdentitySettings>().RoleName);
        Assert.False(stored.GetSettings<AIToolApprovalSettings>().RunsAllWithoutAsking());
        Assert.Equal(AgentAvailability.OnDemand, stored.GetOrCreate<AgentMetadata>().Availability);
        Assert.Same(copy, Assert.Single(updated));
    }

    private static (AIProfileVersionCopies Copies, List<AIProfile> Created, AIProfile Source) Create(int currentVersion, Action<AIProfile> alterOldSnapshot = null, List<AIProfile> updated = null)
    {
        var source = new AIProfile
        {
            ItemId = "profile-1",
            Name = "support",
            DisplayText = "Support",
            WelcomeMessage = "New instructions",
        };
        source.Put(new AIProfileVersionMetadata { Version = currentVersion });

        var oldSnapshot = new AIProfile
        {
            ItemId = "profile-1",
            Name = "support",
            DisplayText = "Support",
            WelcomeMessage = "Old instructions",
        };
        oldSnapshot.Put(new AIProfileVersionMetadata { Version = 3 });
        alterOldSnapshot?.Invoke(oldSnapshot);

        var created = new List<AIProfile>();
        var profileManager = new Mock<IAIProfileManager>();
        profileManager.Setup(x => x.FindByIdAsync("profile-1", It.IsAny<CancellationToken>())).ReturnsAsync(source);
        profileManager.Setup(x => x.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => created.FirstOrDefault(profile => profile.Name == name));
        profileManager.Setup(x => x.NewAsync(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, JsonNode _, CancellationToken _) => new AIProfile { ItemId = "copy-" + name, Name = name });
        profileManager.Setup(x => x.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()))
            .Callback<AIProfile, CancellationToken>((profile, _) => created.Add(profile))
            .Returns(ValueTask.CompletedTask);
        profileManager.Setup(x => x.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Callback<AIProfile, JsonNode, CancellationToken>((profile, _, _) => updated?.Add(profile))
            .Returns(ValueTask.CompletedTask);

        var versionStore = new Mock<IAIProfileVersionStore>();
        versionStore.Setup(x => x.PageAsync("profile-1", It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(([new AIProfileVersion { ProfileId = "profile-1", Version = 3, Snapshot = oldSnapshot }], 1));

        return (new AIProfileVersionCopies(profileManager.Object, versionStore.Object, NullLogger<AIProfileVersionCopies>.Instance), created, source);
    }
}
