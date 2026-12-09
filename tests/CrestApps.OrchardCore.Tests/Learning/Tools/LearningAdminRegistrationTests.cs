using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.AITools;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools;

/// <summary>
/// The Learning module registers its enrollment tools on the Learning feature, the cohort tool on Enrollment by Cohort,
/// both behind the AI Agent feature, and adds learning-admin-agent with every one of them.
/// </summary>
public sealed class LearningAdminRegistrationTests
{
    public static TheoryData<string, bool> Tools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, requiresApproval, _) in LearningAdminToolsTests.Tools)
            {
                data.Add(name, requiresApproval);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Act
        var tools = GetTools(typeof(AIToolsStartup));

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, LearningAdminToolsTests.Tools.Single(candidate => candidate.Name == toolName).Create().Name);
    }

    [Fact]
    public void Startups_AreOnTheirFeatures_BehindTheAIAgentFeature()
    {
        // Act
        var tools = GetFeatures(typeof(AIToolsStartup));
        var cohorts = GetFeatures(typeof(CohortsAIToolsStartup));
        var agents = GetFeatures(typeof(AIAgentStartup));
        var cohortTool = GetTools(typeof(CohortsAIToolsStartup));

        // Assert
        Assert.Equal(LearningConstants.Features.Learning, tools.Feature);
        Assert.Equal(LearningConstants.Features.Cohorts, cohorts.Feature);
        Assert.Equal(LearningConstants.Features.Learning, agents.Feature);
        Assert.All(new[] { tools, cohorts, agents }, startup => Assert.Contains(AIFeatureIds.Agent, startup.Required));
        Assert.Equal(13, GetTools(typeof(AIToolsStartup)).Count);
        Assert.True(Assert.Single(cohortTool).Value.RequiresApproval);
    }

    [Fact]
    public void LearningAdminAgent_CarriesTheEnrollmentClassAndCohortTools_WithinTheLimit()
    {
        // Act
        var agent = GetAgents(typeof(AIAgentStartup))[AIAgentStartup.AgentName];

        // Assert
        Assert.Equal("Learning Admin Agent", agent.DisplayText);
        Assert.InRange(agent.ToolNames.Count, 1, 20);
        Assert.All(LearningAdminToolsTests.Tools, tool => Assert.Contains(tool.Name, agent.ToolNames));
        Assert.Contains(SetLearningCohortsTool.TheName, agent.ToolNames);
        Assert.Contains("listOverdueLearners", agent.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetLearningCohorts_RefusesWithoutManageEnrollments_AndWhatIsNotACourse()
    {
        // Arrange
        var contentManager = new Mock<IContentManager>();
        var (harness, _, _) = await LearningAdminToolsTests.CreateAsync(services => services.AddSingleton(contentManager.Object));
        await using var _ = harness;

        // Act
        var anonymous = await InvokeAsync(harness, new SetLearningCohortsTool(), Anonymous, new() { ["contentItemId"] = "course1", ["cohorts"] = new[] { "c1" } });
        var lacking = await InvokeAsync(harness, new SetLearningCohortsTool(), User("eve", LearningPermissions.ViewEnrollments.Name), new() { ["contentItemId"] = "course1", ["cohorts"] = new[] { "c1" } });

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.Equal(LearningToolBase.Denied(LearningPermissions.ManageEnrollments), lacking);
        contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never());
    }
}
