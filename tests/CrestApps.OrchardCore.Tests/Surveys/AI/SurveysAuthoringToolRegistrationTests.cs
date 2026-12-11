using System.Globalization;
using System.Reflection;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Surveys.AI;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The survey authoring tools are registered by Surveys AI's tools startup with a title, a description and the Surveys
/// category, and ask for approval where the issue marks them [A]; the Surveys Agent carries the twenty authoring tools,
/// each registered by a Surveys AI startup.
/// </summary>
public sealed class SurveysAuthoringToolRegistrationTests
{
    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] AuthoringTools =
    [
        (SurveysAIConstants.Tools.GetSurvey, false, () => new GetSurveyTool()),
        (SurveysAIConstants.Tools.EditSurveyDraft, false, () => new EditSurveyDraftTool()),
        (SurveysAIConstants.Tools.PreviewSurveyPublish, false, () => new PreviewSurveyPublishTool()),
        (SurveysAIConstants.Tools.PublishSurvey, true, () => new PublishSurveyTool()),
        (SurveysAIConstants.Tools.SetSurveyStatus, true, () => new SetSurveyStatusTool()),
        (SurveysAIConstants.Tools.DeleteSurvey, true, () => new DeleteSurveyTool()),
        (SurveysAIConstants.Tools.DuplicateSurvey, false, () => new DuplicateSurveyTool()),
        (SurveysAIConstants.Tools.SaveSurveyAccess, true, () => new SaveSurveyAccessTool()),
        (SurveysAIConstants.Tools.DiscardSurveyDraft, true, () => new DiscardSurveyDraftTool()),
        (SurveysAIConstants.Tools.ResetSurveyAnonymitySecret, true, () => new ResetSurveyAnonymitySecretTool()),
    ];

    private static readonly string[] _agentTools =
    [
        SurveysAIConstants.Tools.ListSurveys,
        SurveysAIConstants.Tools.GetSurvey,
        SurveysAIConstants.Tools.GetSurveyResults,
        SurveysAIConstants.Tools.SummarizeSurveyAnswers,
        SurveysAIConstants.Tools.CreateSurveyDraft,
        SurveysAIConstants.Tools.EditSurveyDraft,
        SurveysAIConstants.Tools.PreviewSurveyPublish,
        SurveysAIConstants.Tools.PublishSurvey,
        SurveysAIConstants.Tools.SetSurveyStatus,
        SurveysAIConstants.Tools.SaveSurveyAccess,
        SurveysAIConstants.Tools.DiscardSurveyDraft,
        SurveysAIConstants.Tools.DuplicateSurvey,
        SurveysAIConstants.Tools.DeleteSurvey,
        SurveysAIConstants.Tools.ListSurveyVersions,
        SurveysAIConstants.Tools.CompareSurveyVersions,
        SurveysAIConstants.Tools.RestoreSurveyVersion,
        SurveysAIConstants.Tools.GetSurveyTranslations,
        SurveysAIConstants.Tools.SaveSurveyTranslations,
        SurveysAIConstants.Tools.CreateSurveyTemplateFromSurvey,
        SurveysAIConstants.Tools.ResetSurveyAnonymitySecret,
    ];

    public static TheoryData<string, bool> Tools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, requiresApproval, _) in AuthoringTools)
            {
                data.Add(name, requiresApproval);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public void AuthoringTool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Arrange
        var tools = Configure<AIToolDefinitionOptions>(typeof(AIToolsStartup)).Tools;

        // Act
        var found = tools.TryGetValue(toolName, out var tool);

        // Assert
        Assert.True(found, $"The tool '{toolName}' is not registered by AIToolsStartup.");
        Assert.Equal(toolName, AuthoringTools.Single(entry => entry.Name == toolName).Create().Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Surveys", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
    }

    [Fact]
    public void ToolsStartup_NeedsTheAIAgentFeature_AndRegistersThirteenTools()
    {
        // Act
        var tools = Configure<AIToolDefinitionOptions>(typeof(AIToolsStartup)).Tools;
        var required = typeof(AIToolsStartup).GetCustomAttribute<RequireFeaturesAttribute>();

        // Assert: the three tools of before 3.0 and the ten authoring tools.
        Assert.Equal(13, tools.Count);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(6, tools.Values.Count(tool => tool.RequiresApproval));
    }

    [Fact]
    public void SurveysAgent_CarriesTheTwentyAuthoringTools_EachRegisteredBySurveysAI()
    {
        // Arrange: every tool every Surveys AI startup registers.
        var registered = typeof(AIToolsStartup).Assembly.GetTypes()
            .Where(type => typeof(StartupBase).IsAssignableFrom(type) && !type.IsAbstract)
            .Where(type => type.GetCustomAttribute<RequireFeaturesAttribute>()?.RequiredFeatureNames.Contains(AIFeatureIds.Agent) == true)
            .SelectMany(type => Configure<AIToolDefinitionOptions>(type).Tools.Keys)
            .ToHashSet(StringComparer.Ordinal);

        // Act
        var agent = Configure<AIAgentOptions>(typeof(AIAgentStartup)).Agents[AIAgentStartup.AgentName];

        // Assert
        Assert.Equal("Surveys Agent", agent.DisplayText?.ToString());
        Assert.Equal(_agentTools.Order(StringComparer.Ordinal), agent.ToolNames.Order(StringComparer.Ordinal));
        Assert.True(agent.ToolNames.Count <= AIAgentOptions.DefaultMaxToolCount);
        Assert.All(AuthoringTools, tool => Assert.Contains(tool.Name, agent.ToolNames));
        Assert.All(agent.ToolNames, toolName => Assert.True(registered.Contains(toolName), $"The agent's tool '{toolName}' is not registered by a Surveys AI startup yet."));
    }

    private static T Configure<T>(Type startupType)
        where T : class
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughLocalizer<>).MakeGenericType(startupType));
        var startup = startupType.GetConstructors().Single().GetParameters().Length == 0
            ? (StartupBase)Activator.CreateInstance(startupType)
            : (StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<T>>().Value;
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
