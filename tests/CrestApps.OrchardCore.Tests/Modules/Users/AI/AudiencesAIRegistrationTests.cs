using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.AI.Audiences;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.Users.AI;

/// <summary>
/// The cohort and audience tools are registered by startups of their own features that need the AI Agent feature,
/// with Title Case titles, a description and a category; only the two deletes ask, as destructive tools. The Audiences
/// Agent carries all twelve.
/// </summary>
public sealed class AudiencesAIRegistrationTests
{
    public static TheoryData<string, string, bool> AudienceTools => new()
    {
        { ListUserAudiencesTool.TheName, "List User Audiences", false },
        { ListAudienceRuleOptionsTool.TheName, "List Audience Rule Options", false },
        { SaveUserAudienceTool.TheName, "Save User Audience", false },
        { DeleteUserAudienceTool.TheName, "Delete User Audience", true },
        { ListAudienceMembersTool.TheName, "List Audience Members", false },
        { CheckAudienceMembershipTool.TheName, "Check Audience Membership", false },
    };

    public static TheoryData<string, string, bool> CohortTools => new()
    {
        { ListCohortsTool.TheName, "List Cohorts", false },
        { ListCohortMembersTool.TheName, "List Cohort Members", false },
        { SaveCohortTool.TheName, "Save Cohort", false },
        { AddCohortMembersTool.TheName, "Add Cohort Members", false },
        { RemoveCohortMembersTool.TheName, "Remove Cohort Members", false },
        { DeleteCohortTool.TheName, "Delete Cohort", true },
    };

    [Theory]
    [MemberData(nameof(AudienceTools))]
    public void AnAudienceTool_IsRegisteredWithItsTexts(string toolName, string title, bool destructive)
    {
        // Arrange
        using var provider = Build(new AudiencesAIToolsStartup(new PassThroughStringLocalizer<AudiencesAIToolsStartup>()));

        // Act & Assert
        AssertTool(provider, toolName, title, "Audiences", destructive);
    }

    [Theory]
    [MemberData(nameof(CohortTools))]
    public void ACohortTool_IsRegisteredWithItsTexts(string toolName, string title, bool destructive)
    {
        // Arrange
        using var provider = Build(new CohortsAIToolsStartup(new PassThroughStringLocalizer<CohortsAIToolsStartup>()));

        // Act & Assert
        AssertTool(provider, toolName, title, "Cohorts", destructive);
    }

    [Theory]
    [InlineData(typeof(AudiencesAIToolsStartup), UsersConstants.Feature.Audiences)]
    [InlineData(typeof(CohortsAIToolsStartup), UsersConstants.Feature.Cohorts)]
    [InlineData(typeof(AudiencesAIAgentStartup), UsersConstants.Feature.Audiences)]
    public void TheStartup_BelongsToItsFeature_AndNeedsTheAIAgentFeature(Type startup, string feature)
    {
        // Act
        var required = startup.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var owner = startup.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        // Assert
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(feature, owner.FeatureName);
    }

    [Fact]
    public void TheAudiencesAgent_CarriesEveryCohortAndAudienceTool()
    {
        // Arrange
        using var provider = Build(
            new AudiencesAIToolsStartup(new PassThroughStringLocalizer<AudiencesAIToolsStartup>()),
            new CohortsAIToolsStartup(new PassThroughStringLocalizer<CohortsAIToolsStartup>()),
            new AudiencesAIAgentStartup(new PassThroughStringLocalizer<AudiencesAIAgentStartup>()));

        // Act
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[AudiencesAIAgentStartup.AgentName];
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;

        // Assert
        Assert.Equal("Audiences Agent", agent.DisplayText);
        Assert.Equal(12, agent.ToolNames.Count);
        Assert.All(agent.ToolNames, toolName => Assert.True(tools.TryGetTool(toolName, out _), $"'{toolName}' is not registered."));
        Assert.Contains(SaveUserAudienceTool.TheName, agent.Instructions);
        Assert.Contains(ListAudienceRuleOptionsTool.TheName, agent.Instructions);
    }

    private static void AssertTool(ServiceProvider provider, string toolName, string title, string category, bool destructive)
    {
        var found = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools.TryGetValue(toolName, out var tool);

        Assert.True(found, $"The tool '{toolName}' is not registered.");
        Assert.Equal(title, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal(category, tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(destructive ? AIToolKind.Destructive : AIToolKind.Unspecified, tool.Kind);
        Assert.Equal(destructive, tool.RequiresApproval);
    }

    private static ServiceProvider Build(params StartupBase[] startups)
    {
        var services = new ServiceCollection();

        foreach (var startup in startups)
        {
            startup.ConfigureServices(services);
        }

        return services.BuildServiceProvider();
    }
}
