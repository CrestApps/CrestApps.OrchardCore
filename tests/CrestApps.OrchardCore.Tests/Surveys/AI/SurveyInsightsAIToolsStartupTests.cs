using System.Globalization;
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
/// The Surveys AI tools that summarize answers, translate a survey and work with its versions are registered while the
/// AI Agent feature is on, with a title, a description and the Surveys category; restoring a version over the draft
/// asks for approval.
/// </summary>
public sealed class SurveyInsightsAIToolsStartupTests
{
    public static TheoryData<string, bool> Tools => new()
    {
        { SurveysAIConstants.Tools.SummarizeSurveyAnswers, false },
        { SurveysAIConstants.Tools.GetSurveyTranslations, false },
        { SurveysAIConstants.Tools.SaveSurveyTranslations, false },
        { SurveysAIConstants.Tools.ListSurveyVersions, false },
        { SurveysAIConstants.Tools.CompareSurveyVersions, false },
        { SurveysAIConstants.Tools.RestoreSurveyVersion, true },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Act
        var found = GetTools().TryGetValue(toolName, out var tool);

        // Assert
        Assert.True(found, $"The tool '{toolName}' is not registered.");
        Assert.Equal(toolName, Create(toolName).Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.False(string.IsNullOrWhiteSpace(Create(toolName).Description));
        Assert.Equal("Surveys", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
    }

    [Fact]
    public void TheStartup_RegistersOnlyItsSixTools_WhileTheAgentFeatureIsOn()
    {
        // Act
        var tools = GetTools();
        var required = typeof(SurveyInsightsAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false)
            .Cast<RequireFeaturesAttribute>()
            .Single();

        // Assert
        Assert.Equal(6, tools.Count);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            SurveysAIConstants.Tools.SummarizeSurveyAnswers => new SummarizeSurveyAnswersTool(),
            SurveysAIConstants.Tools.GetSurveyTranslations => new GetSurveyTranslationsTool(),
            SurveysAIConstants.Tools.SaveSurveyTranslations => new SaveSurveyTranslationsTool(),
            SurveysAIConstants.Tools.ListSurveyVersions => new ListSurveyVersionsTool(),
            SurveysAIConstants.Tools.CompareSurveyVersions => new CompareSurveyVersionsTool(),
            SurveysAIConstants.Tools.RestoreSurveyVersion => new RestoreSurveyVersionTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools()
    {
        var services = new ServiceCollection();

        new SurveyInsightsAIToolsStartup(new PassThroughLocalizer<SurveyInsightsAIToolsStartup>()).ConfigureServices(services);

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
