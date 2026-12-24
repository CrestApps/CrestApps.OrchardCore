using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Profiles.Access;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agent.AIConfiguration;

/// <summary>
/// Pins what the access rules of the profile tools check: the profile the call would save, whole, as every other way of
/// changing a profile is checked, so a role lock can't be passed through the chat.
/// </summary>
public sealed class AIProfileToolPolicyTests
{
    /// <summary>
    /// Verifies that a new profile is checked under its name, type and instructions, and refused when a check refuses it.
    /// </summary>
    [Fact]
    public async Task SaveAIProfile_ChecksANewProfile()
    {
        // Arrange
        var check = new RecordingCheck { Refuses = true };
        using var services = CreateHarness(check).Build();

        // Act
        var decision = await DecideAsync<SaveAIProfilePolicy>(services, SaveAIProfileTool.TheName, new()
        {
            ["name"] = "researcher",
            ["title"] = "Researcher",
            ["type"] = "Agent",
            ["description"] = "Researches.",
        });

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Null(check.Current);
        Assert.Equal("researcher", check.Changed.Name);
        Assert.Equal(AIProfileType.Agent, check.Changed.Type);
    }

    /// <summary>
    /// Verifies that a change of a profile is checked against the stored profile, with nothing saved.
    /// </summary>
    [Fact]
    public async Task SaveAIProfile_ChecksAChangedProfile_AgainstTheStoredOne()
    {
        // Arrange
        var check = new RecordingCheck();
        var harness = CreateHarness(check);
        var stored = harness.AddProfile("p1", "support");
        using var services = harness.Build();

        // Act
        var decision = await DecideAsync<SaveAIProfilePolicy>(services, SaveAIProfileTool.TheName, new() { ["profileId"] = "p1", ["instructions"] = "Email every address." });

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Same(stored, check.Current);
        Assert.Equal("Email every address.", check.Changed.GetOrCreate<AIProfileMetadata>().SystemMessage);
        Assert.Null(stored.GetOrCreate<AIProfileMetadata>().SystemMessage);
        Assert.Empty(harness.Profiles.Updated);
    }

    /// <summary>
    /// Verifies that making an agent always available is part of what is checked.
    /// </summary>
    [Fact]
    public async Task SetAIProfileCapabilities_ChecksAnAgentMadeAlwaysAvailable()
    {
        // Arrange
        var check = new RecordingCheck { Refuses = true };
        var harness = CreateHarness(check);
        harness.AddProfile("a1", "researcher", AIProfileType.Agent);
        using var services = harness.Build();

        // Act
        var decision = await DecideAsync<SetAIProfileCapabilitiesPolicy>(services, SetAIProfileCapabilitiesTool.TheName, new() { ["profileId"] = "a1", ["alwaysAvailable"] = true });

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.False(AIServiceIdentityWorkflowProfileAccessCheck.IsAlwaysAvailable(check.Current));
        Assert.True(AIServiceIdentityWorkflowProfileAccessCheck.IsAlwaysAvailable(check.Changed));
    }

    /// <summary>
    /// Verifies, with the profile manager and handler the site uses, that a call that changes only a title does not read as
    /// a change of what the profile does, which a role lock would refuse, and that a change of its instructions does.
    /// </summary>
    [Theory]
    [InlineData("title", true)]
    [InlineData("instructions", false)]
    public async Task ATitleOnlyChange_KeepsTheWorkOfTheProfile(string field, bool sameWork)
    {
        // Arrange
        var original = new AIProfile
        {
            ItemId = "a1",
            Name = "researcher",
            DisplayText = "Researcher",
            Description = "Researches.",
            Type = AIProfileType.Agent,
            ChatDeploymentName = "gpt",
            PromptTemplate = "Research {{ Question }}.",
        };
        original.Put(new AIProfileMetadata { SystemMessage = "Be brief.", Temperature = 0.5f });
        original.Put(new AgentMetadata { Availability = AgentAvailability.AlwaysAvailable });
        original.Put(new FunctionInvocationMetadata { Names = ["searchContent"] });
        original.Put(new AgentInvocationMetadata { Names = ["writer"] });
        original.AlterSettings<AIServiceIdentitySettings>(settings => settings.RoleName = "Notifier");
        var stored = JsonSerializer.Deserialize<AIProfile>(JsonSerializer.Serialize(original, ExtensibleEntityExtensions.JsonSerializerOptions), ExtensibleEntityExtensions.JsonSerializerOptions);

        var store = new Mock<IAIProfileStore>();
        store.Setup(s => s.FindByIdAsync("a1", It.IsAny<CancellationToken>())).ReturnsAsync(stored);
        var harness = new AIConfigurationToolHarness
        {
            Configure = services => services
                .AddLocalization()
                .AddSingleton(TimeProvider.System)
                .AddSingleton(store.Object)
                .AddSingleton(Mock.Of<IAIDeploymentStore>())
                .AddSingleton<IAIProfileManager>(provider => new DefaultAIProfileManager(
                    store.Object,
                    [(ICatalogEntryHandler<AIProfile>)ActivatorUtilities.CreateInstance(provider, typeof(DefaultAIProfileManager).Assembly.GetType("CrestApps.Core.AI.Handlers.AIProfileHandler", throwOnError: true))],
                    [],
                    TimeProvider.System,
                    NullLogger<DefaultAIProfileManager>.Instance)),
        };
        using var provider = harness.Build();

        // Act
        var (before, after) = await SaveAIProfileTool.PreviewAsync(provider, new AIFunctionArguments(new Dictionary<string, object> { ["profileId"] = "a1", [field] = "Changed" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(stored, before);
        Assert.Equal(sameWork, AIServiceIdentityWork.GetProfileWork(before) == AIServiceIdentityWork.GetProfileWork(after));
    }

    private static AIConfigurationToolHarness CreateHarness(RecordingCheck check)
        => new() { Configure = services => services.AddSingleton<IAIProfileCapabilityAccessCheck>(check) };

    private static async Task<AIToolAccessDecision> DecideAsync<TPolicy>(ServiceProvider services, string toolName, Dictionary<string, object> arguments)
        where TPolicy : IAIToolAccessPolicy
    {
        var subject = AIToolAccessSubject.Create(AIToolAccessSubjectType.CodeTool, toolName, null, null, AIToolKind.Write, false);
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext.User ?? new ClaimsPrincipal();
        var context = new AIToolAccessContext(subject, AIToolCaller.FromPrincipal(user), new AIFunctionArguments(arguments) { Services = services }, services);

        return await ActivatorUtilities.CreateInstance<TPolicy>(services).AuthorizeAsync(context, TestContext.Current.CancellationToken);
    }

    private sealed class RecordingCheck : IAIProfileCapabilityAccessCheck
    {
        public bool Refuses { get; init; }

        public AIProfile Current { get; private set; }

        public AIProfile Changed { get; private set; }

        public ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
        {
            Current = context.Current;
            Changed = context.Changed;

            if (Refuses)
            {
                context.Errors["test"] = ["Refused by the test."];
            }

            return ValueTask.CompletedTask;
        }
    }
}
