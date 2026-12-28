using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// The copy of an earlier version runs its own post-session tasks, so it takes the profile's role only when those tasks
/// are the ones the role was chosen for.
/// </summary>
public sealed class AIProfileVersionCopyRoleTests
{
    private const string CurrentPrompt = "Summarize the conversation.";

    [Fact]
    public async Task ACopyWithOtherPostSessionTasks_HasNoRole()
    {
        // Arrange
        var site = new Site("Refund the customer.");

        // Act
        var copy = await site.Copies.GetOrCreateAsync("profile-1", 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(RoleOf(copy));
        Assert.Null(await GetRunRoleAsync(site, copy));
    }

    [Fact]
    public async Task ACopyWithTheSamePostSessionTasks_KeepsTheCurrentRole()
    {
        // Arrange
        var site = new Site(CurrentPrompt);

        // Act
        var copy = await site.Copies.GetOrCreateAsync("profile-1", 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Current role", RoleOf(copy));
        Assert.Equal("Current role", await GetRunRoleAsync(site, copy));
    }

    [Fact]
    public async Task ACopyWithATaskAddedUnderAnotherCasing_HasNoRole()
    {
        // Arrange: a stored version may hold the settings under another casing, which reads back as the same settings.
        var site = new Site(CurrentPrompt, snapshot =>
        {
            snapshot.Settings.Remove(nameof(AIProfilePostSessionSettings));
            snapshot.Settings["aiProfilePostSessionSettings"] = JsonNode.Parse("""{ "EnablePostSessionProcessing": true, "PostSessionTasks": [ { "Name": "refund", "Instructions": "Refund the customer." } ] }""");
        });

        // Act
        var copy = await site.Copies.GetOrCreateAsync("profile-1", 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(RoleOf(copy));
    }

    [Fact]
    public async Task ACopyMadeBefore_LosesTheRoleWhenFetched_AndIsSaved()
    {
        // Arrange
        var site = new Site("Refund the customer.");
        var copy = await site.Copies.GetOrCreateAsync("profile-1", 3, TestContext.Current.CancellationToken);
        copy.WithSettings(new AIServiceIdentitySettings { RoleName = "Current role" });

        // Act
        var fetched = await site.Copies.GetOrCreateAsync("profile-1", 3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(copy, fetched);
        Assert.Null(RoleOf(fetched));
        Assert.Same(copy, Assert.Single(site.Updated));
    }

    /// <summary>
    /// Verifies that a conversation already on a copy made before does not run the copy's tasks as the saved role, though
    /// nothing fetches the copy again before the conversation ends.
    /// </summary>
    [Fact]
    public async Task AConversationThatEndsOnACopyMadeBefore_DoesNotUseItsSavedRole()
    {
        // Arrange
        var site = new Site("Refund the customer.");
        var copy = await site.Copies.GetOrCreateAsync("profile-1", 3, TestContext.Current.CancellationToken);
        copy.WithSettings(new AIServiceIdentitySettings { RoleName = "Current role" });

        // Act
        var role = await GetRunRoleAsync(site, copy);

        // Assert
        Assert.Null(role);
    }

    private static async Task<string> GetRunRoleAsync(Site site, AIProfile profile)
    {
        var services = new ServiceCollection()
            .AddSingleton(site.ProfileManager)
            .BuildServiceProvider();

        return await new AIProfilePostSessionRoleSource().GetRoleNameAsync(
            new AIServiceIdentityContext(AIServiceIdentityKind.PostSession, services) { ProfileId = profile.ItemId },
            TestContext.Current.CancellationToken);
    }

    private static string RoleOf(AIProfile profile)
        => AISourceCatalogApi.AsStored(profile).GetSettings<AIServiceIdentitySettings>()?.RoleName;

    private sealed class Site
    {
        private readonly List<AIProfile> _created = [];

        public Site(string oldPrompt)
            : this(oldPrompt, alterOldSnapshot: null)
        {
        }

        public Site(string oldPrompt, Action<AIProfile> alterOldSnapshot)
        {
            var source = CreateProfile(4, CurrentPrompt);
            source.WithSettings(new AIServiceIdentitySettings { RoleName = "Current role" });

            var oldSnapshot = CreateProfile(3, oldPrompt);
            oldSnapshot.WithSettings(new AIServiceIdentitySettings { RoleName = "Old role" });
            alterOldSnapshot?.Invoke(oldSnapshot);

            var profileManager = new Mock<IAIProfileManager>();
            profileManager.Setup(x => x.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => id == source.ItemId ? source : _created.FirstOrDefault(profile => profile.ItemId == id));
            profileManager.Setup(x => x.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string name, CancellationToken _) => _created.FirstOrDefault(profile => profile.Name == name));
            profileManager.Setup(x => x.NewAsync(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string name, JsonNode _, CancellationToken _) => new AIProfile { ItemId = "copy-" + name, Name = name });
            profileManager.Setup(x => x.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()))
                .Callback<AIProfile, CancellationToken>((profile, _) => _created.Add(profile))
                .Returns(ValueTask.CompletedTask);
            profileManager.Setup(x => x.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .Callback<AIProfile, JsonNode, CancellationToken>((profile, _, _) => Updated.Add(profile))
                .Returns(ValueTask.CompletedTask);

            var versionStore = new Mock<IAIProfileVersionStore>();
            versionStore.Setup(x => x.PageAsync(source.ItemId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(([new AIProfileVersion { ProfileId = source.ItemId, Version = 3, Snapshot = oldSnapshot }], 1));

            ProfileManager = profileManager.Object;
            Copies = new AIProfileVersionCopies(profileManager.Object, versionStore.Object, NullLogger<AIProfileVersionCopies>.Instance);
        }

        public AIProfileVersionCopies Copies { get; }

        public IAIProfileManager ProfileManager { get; }

        public List<AIProfile> Updated { get; } = [];

        private static AIProfile CreateProfile(int version, string prompt)
        {
            var profile = new AIProfile { ItemId = "profile-1", Name = "support", DisplayText = "Support" };
            profile.Put(new AIProfileVersionMetadata { Version = version });
            profile.WithSettings(new AIProfilePostSessionSettings
            {
                EnablePostSessionProcessing = true,
                PostSessionTasks = [new PostSessionTask { Name = "task", Instructions = prompt }],
            });

            return profile;
        }
    }
}
