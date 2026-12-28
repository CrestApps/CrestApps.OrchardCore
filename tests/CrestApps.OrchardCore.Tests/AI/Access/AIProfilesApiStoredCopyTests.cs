using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Drives the profiles API endpoints themselves, not the checks they call, with a setting named in other casing than its
/// type. A profile manager may keep such a key beside the typed name in memory, where a check reading the typed name
/// misses it, while the stored record reads it back ignoring case. The endpoints check a copy that reads as stored.
/// </summary>
public sealed class AIProfilesApiStoredCopyTests
{
    private static readonly ClaimsPrincipal _manager = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "manager"), new Claim(ClaimTypes.Name, "manager")], "Identity.Application"));

    /// <summary>
    /// Verifies that a new agent sent with its access rule in camelCase is refused when the rule lets in more callers than
    /// the caller may allow, and that nothing is created.
    /// </summary>
    [Fact]
    public async Task Create_ARuleNamedInOtherCasing_IsCheckedAndNothingIsCreated()
    {
        // Arrange
        var manager = new CaseSensitiveProfileManager();
        var body = JsonNode.Parse("""{"Name":"open-agent","DisplayText":"Open","Type":"Agent","Properties":{"aiAgentAccessMetadata":{"Callers":"Anyone"}}}""").AsObject();

        // Act
        var result = await AIProfilesApiEndpoints.CreateAsync(body, CreateContext(), Authorization(), manager.Object, Mock.Of<IAIToolAccessEvaluator>(), Instances(), Microsoft.Extensions.Options.Options.Create(new AIToolDefinitionOptions()));

        // Assert
        var problem = Assert.IsType<ValidationProblem>(result.Result);
        Assert.True(problem.ProblemDetails.Errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
        Assert.Empty(manager.Created);
    }

    /// <summary>
    /// Verifies that a change to a stored agent that sends its access rule in camelCase, when the agent stores no rule
    /// yet, is refused and nothing is saved.
    /// </summary>
    [Fact]
    public async Task Update_ARuleTheAgentDoesNotStoreYet_NamedInOtherCasing_IsCheckedAndNothingIsSaved()
    {
        // Arrange
        var manager = new CaseSensitiveProfileManager();
        manager.Stored = new AIProfile { ItemId = "agent1", Name = "support", DisplayText = "Support", Type = AIProfileType.Agent };
        var body = JsonNode.Parse("""{"Properties":{"aiAgentAccessMetadata":{"Callers":"Anyone"}}}""").AsObject();

        // Act
        var result = await AIProfilesApiEndpoints.UpdateAsync("agent1", body, CreateContext(), Authorization(), manager.Object, Mock.Of<IAIToolAccessEvaluator>(), Instances(), Microsoft.Extensions.Options.Options.Create(new AIToolDefinitionOptions()));

        // Assert
        var problem = Assert.IsType<ValidationProblem>(result.Result);
        Assert.True(problem.ProblemDetails.Errors.ContainsKey(AIAgentAccessProfileAccessCheck.ErrorKey));
        Assert.Empty(manager.Updated);
    }

    /// <summary>
    /// Verifies that the copy reads a setting named in other casing under its type, in both <c>Properties</c> and
    /// <c>Settings</c>, while the original that kept the names as sent does not.
    /// </summary>
    [Fact]
    public void AsStored_ReadsSettingsNamedInOtherCasing_InPropertiesAndSettings()
    {
        // Arrange
        var profile = CaseSensitiveProfileManager.Build(JsonNode.Parse("""{"Type":"Agent","Properties":{"aiAgentAccessMetadata":{"Callers":"Anyone"}},"Settings":{"aiProfileSettings":{"LockSystemMessage":true}}}""").AsObject());

        // Act
        var stored = AISourceCatalogApi.AsStored(profile);

        // Assert
        Assert.False(profile.TryGet<AIAgentAccessMetadata>(out _));
        Assert.True(stored.TryGet<AIAgentAccessMetadata>(out var rule));
        Assert.Equal(AIToolCallers.Anyone, rule.Callers);
        Assert.True(stored.GetSettings<AIProfileSettings>().LockSystemMessage);
    }

    /// <summary>
    /// Verifies that the older names of the deployments change them, that the current names win, and that no older name
    /// is left for the profile to keep.
    /// </summary>
    [Theory]
    [InlineData("""{"ChatDeploymentId":"new","UtilityDeploymentId":"small"}""", "new", "small")]
    [InlineData("""{"DeploymentId":"older","ChatDeploymentId":"new"}""", "new", "stored-utility")]
    [InlineData("""{"chatDeploymentName":"current","deploymentId":"older"}""", "current", "stored-utility")]
    public async Task Update_TheOlderDeploymentNames_ChangeTheDeployments(string sent, string chat, string utility)
    {
        // Arrange
        JsonObject saved = null;
        var manager = new Mock<IAIProfileManager>();
        manager.Setup(m => m.FindByIdAsync("p1", It.IsAny<CancellationToken>())).ReturnsAsync(new AIProfile
        {
            ItemId = "p1",
            Name = "support",
            DisplayText = "Support",
            ChatDeploymentName = "stored-chat",
            UtilityDeploymentName = "stored-utility",
        });
        manager.Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns((JsonNode data, CancellationToken _) =>
            {
                saved = (JsonObject)data.DeepClone();

                return ValueTask.FromResult(CaseSensitiveProfileManager.Build(saved));
            });
        manager.Setup(m => m.ValidateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());

        // Act
        await AIProfilesApiEndpoints.UpdateAsync("p1", JsonNode.Parse(sent).AsObject(), CreateContext(), Authorization(), manager.Object, Mock.Of<IAIToolAccessEvaluator>(), Instances(), Microsoft.Extensions.Options.Options.Create(new AIToolDefinitionOptions()));

        // Assert
        var stored = saved.ToDictionary(property => property.Key, property => property.Value?.ToString(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(chat, stored[nameof(AIProfile.ChatDeploymentName)]);
        Assert.Equal(utility, stored[nameof(AIProfile.UtilityDeploymentName)]);
        Assert.DoesNotContain(stored.Keys, key => key.EndsWith("DeploymentId", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Verifies that JSON the checks and the save would read differently is refused, and nothing is saved: settings that are
    /// not an object, which the save skips and the checks took for empty, and a name given twice in different casing.
    /// </summary>
    [Theory]
    [InlineData("Settings", """{"DisplayText":"New","Settings":null}""")]
    [InlineData("settings", """{"settings":[]}""")]
    [InlineData("Properties", """{"Properties":"none"}""")]
    [InlineData("properties", """{"Properties":{},"properties":{"AIAgentAccessMetadata":{"Callers":"Anyone"}}}""")]
    [InlineData("callers", """{"Properties":{"AIAgentAccessMetadata":{"Callers":"Default","callers":"Anyone"}}}""")]
    [InlineData("name", """{"Properties":{"Other":{"List":[{"Name":"a","name":"b"}]}}}""")]
    public async Task Save_JsonThatCanBeReadInTwoWays_IsRefusedAndNothingIsSaved(string name, string sent)
    {
        // Arrange
        var manager = new CaseSensitiveProfileManager();
        manager.Stored = new AIProfile { ItemId = "agent1", Name = "support", DisplayText = "Support", Type = AIProfileType.Agent };
        var options = Microsoft.Extensions.Options.Options.Create(new AIToolDefinitionOptions());

        // Act
        var updated = await AIProfilesApiEndpoints.UpdateAsync("agent1", JsonNode.Parse(sent).AsObject(), CreateContext(), Authorization(), manager.Object, Mock.Of<IAIToolAccessEvaluator>(), Instances(), options);
        var created = await AIProfilesApiEndpoints.CreateAsync(JsonNode.Parse(sent).AsObject(), CreateContext(), Authorization(), manager.Object, Mock.Of<IAIToolAccessEvaluator>(), Instances(), options);

        // Assert
        Assert.True(Assert.IsType<ValidationProblem>(updated.Result).ProblemDetails.Errors.ContainsKey(name));
        Assert.True(Assert.IsType<ValidationProblem>(created.Result).ProblemDetails.Errors.ContainsKey(name));
        Assert.Empty(manager.Updated);
        Assert.Empty(manager.Created);
    }

    private static DefaultHttpContext CreateContext()
        => new()
        {
            User = _manager,
            RequestServices = new ServiceCollection()
                .AddSingleton<IAIProfileCapabilityAccessCheck>(new AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditorTestFactory.Create()))
                .BuildServiceProvider(),
        };

    private static FakeAuthorizationService Authorization()
        => new((permission, _) => permission.Name == AIPermissions.ManageAIProfiles.Name);

    private static IAIToolInstanceAccessor Instances()
    {
        var instances = new Mock<IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAccessibleInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        instances.Setup(accessor => accessor.GetAllInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return instances.Object;
    }

    // A profile manager that builds profiles keeping the names as sent, in a dictionary that matches them by case.
    private sealed class CaseSensitiveProfileManager
    {
        public CaseSensitiveProfileManager()
        {
            var mock = new Mock<IAIProfileManager>();
            mock.Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .Returns((JsonNode data, CancellationToken _) => ValueTask.FromResult(Build(data as JsonObject ?? [])));
            mock.Setup(m => m.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns((string id, CancellationToken _) => ValueTask.FromResult(Stored?.ItemId == id ? Stored : null));
            mock.Setup(m => m.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((AIProfile)null);
            mock.Setup(m => m.GetAsync(It.IsAny<AIProfileType>(), It.IsAny<CancellationToken>())).ReturnsAsync(Enumerable.Empty<AIProfile>());
            mock.Setup(m => m.ValidateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());
            mock.Setup(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()))
                .Callback((AIProfile profile, CancellationToken _) => Created.Add(profile))
                .Returns(ValueTask.CompletedTask);
            mock.Setup(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .Callback((AIProfile profile, JsonNode _, CancellationToken _) => Updated.Add(profile))
                .Returns(ValueTask.CompletedTask);
            Object = mock.Object;
        }

        public IAIProfileManager Object { get; }

        public AIProfile Stored { get; set; }

        public List<AIProfile> Created { get; } = [];

        public List<AIProfile> Updated { get; } = [];

        public static AIProfile Build(JsonObject data)
        {
            var profile = new AIProfile
            {
                ItemId = data["ItemId"]?.GetValue<string>() ?? "new",
                Name = data["Name"]?.GetValue<string>(),
                DisplayText = data["DisplayText"]?.GetValue<string>(),
                Type = Enum.TryParse<AIProfileType>(data["Type"]?.ToString(), out var type) ? type : AIProfileType.Chat,
            };

            if (data["Properties"] is JsonObject properties)
            {
                profile.Properties = JsonSerializer.Deserialize<Dictionary<string, object>>(properties.ToJsonString());
            }

            if (data["Settings"] is JsonObject settings)
            {
                profile.Settings = JsonSerializer.Deserialize<Dictionary<string, object>>(settings.ToJsonString());
            }

            return profile;
        }
    }
}
