using System.Globalization;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The survey distribution tools are registered by the startup of the feature their services need (the invitation tools
/// only with Survey Invitations), with a title, a description, the Surveys category and the approval their row asks for,
/// and the Survey Distribution Agent carries every one of them.
/// </summary>
public sealed class SurveyDistributionToolRegistrationTests
{
    private static readonly (string Name, bool RequiresApproval, Type Startup)[] _tools =
    [
        (SurveysAIConstants.Tools.ListSurveyCollectors, false, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.SaveSurveyCollector, false, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.SetSurveyCollectorStatus, true, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.GetSurveyCollectorQrCode, false, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.GrantSurveyAccommodation, false, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.ListSurveyAccommodations, false, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.RevokeSurveyAccommodation, true, typeof(SurveyDistributionAIToolsStartup)),
        (SurveysAIConstants.Tools.SaveSurveyInvitationSettings, false, typeof(SurveyInvitationsAIToolsStartup)),
        (SurveysAIConstants.Tools.InviteToSurvey, true, typeof(SurveyInvitationsAIToolsStartup)),
        (SurveysAIConstants.Tools.SendSurveyInvitations, true, typeof(SurveyInvitationsAIToolsStartup)),
        (SurveysAIConstants.Tools.SendSurveyReminders, true, typeof(SurveyInvitationsAIToolsStartup)),
        (SurveysAIConstants.Tools.ListSurveyInvitations, false, typeof(SurveyInvitationsAIToolsStartup)),
    ];

    public static TheoryData<string, bool> Tools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, requiresApproval, _) in _tools)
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
        // Arrange
        var (_, _, startup) = _tools.Single(tool => tool.Name == toolName);

        // Act
        var found = GetTools(startup).TryGetValue(toolName, out var tool);

        // Assert
        Assert.True(found, $"The tool '{toolName}' is not registered by {startup.FullName}.");
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Surveys", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
    }

    [Fact]
    public void Startups_RegisterOnlyTheirToolsAndNeedTheirFeatures()
    {
        // Arrange
        var expected = new Dictionary<Type, string[]>
        {
            [typeof(SurveyDistributionAIToolsStartup)] = [AIFeatureIds.Agent],
            [typeof(SurveyInvitationsAIToolsStartup)] = [AIFeatureIds.Agent, SurveysConstants.Features.Invitations],
        };

        foreach (var (startup, features) in expected)
        {
            // Act
            var tools = GetTools(startup);
            var required = startup.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false)
                .Cast<RequireFeaturesAttribute>()
                .Single();

            // Assert
            Assert.Equal(_tools.Where(tool => tool.Startup == startup).Select(tool => tool.Name).Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));
            Assert.Equal(features.Order(StringComparer.Ordinal), required.RequiredFeatureNames.Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public void Agent_CarriesTheDistributionToolsAndListSurveys()
    {
        // Arrange
        var services = new ServiceCollection();
        new SurveyDistributionAgentStartup(new PassThroughLocalizer<SurveyDistributionAgentStartup>()).ConfigureServices(services);
        var startupType = typeof(SurveyDistributionAgentStartup);

        // Act
        using var provider = services.BuildServiceProvider();
        var agents = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents;
        var registered = GetTools(typeof(SurveyDistributionAIToolsStartup)).Keys
            .Concat(GetTools(typeof(SurveyInvitationsAIToolsStartup)).Keys)
            .Concat(GetTools(typeof(AIToolsStartup)).Keys)
            .ToHashSet(StringComparer.Ordinal);

        // Assert
        var agent = Assert.Single(agents.Values);
        Assert.Equal(SurveyDistributionAgentStartup.AgentName, agent.Name);
        Assert.Equal("Survey Distribution Agent", agent.DisplayText);
        Assert.False(string.IsNullOrWhiteSpace(agent.Description));
        Assert.False(string.IsNullOrWhiteSpace(agent.Instructions));
        // Supporting tools count toward the agent's 20, wherever the definition keeps them.
        var supporting = agent.GetType().GetProperty("SupportingToolNames")?.GetValue(agent) as IEnumerable<string> ?? [];
        var carried = agent.ToolNames.Concat(supporting).ToHashSet(StringComparer.Ordinal);

        Assert.InRange(agent.ToolNames.Count, 1, 20);
        Assert.Equal(13, carried.Count);
        Assert.All(carried, toolName => Assert.Contains(toolName, registered));
        Assert.All(_tools, tool => Assert.Contains(tool.Name, agent.ToolNames));
        Assert.Contains(SurveysAIConstants.Tools.ListSurveys, carried);
        Assert.Contains(AIFeatureIds.Agent, startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single().RequiredFeatureNames);
    }

    [Fact]
    public void Agent_KeepsTheAccommodationToolNamesTheLearningGradingAgentUses()
    {
        // The learning area's grading agent names these two tools by string.
        Assert.Equal("grantSurveyAccommodation", SurveysAIConstants.Tools.GrantSurveyAccommodation);
        Assert.Equal("listSurveyAccommodations", SurveysAIConstants.Tools.ListSurveyAccommodations);
    }

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType)
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughLocalizer<>).MakeGenericType(startupType));
        var startup = (StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
