using System.Globalization;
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
/// The response, grading, bank and template tools are registered by SurveyResponsesAIToolsStartup with their texts, the
/// Surveys category and approval where they delete or change many grades, and the Survey Responses Agent names at most
/// 20 tools, each a registered tool or a generic record tool.
/// </summary>
public sealed class SurveyResponsesAIStartupTests
{
    private static readonly (string Name, bool RequiresApproval)[] _tools =
    [
        (SurveysAIConstants.Tools.ListSurveyResponses, false),
        (SurveysAIConstants.Tools.GetSurveyResponse, false),
        (SurveysAIConstants.Tools.ListSurveyGradingQueue, false),
        (SurveysAIConstants.Tools.GradeSurveyResponse, false),
        (SurveysAIConstants.Tools.ChangeSurveyResponseScore, false),
        (SurveysAIConstants.Tools.RegradeSurveyResponse, false),
        (SurveysAIConstants.Tools.VoidSurveyResponse, true),
        (SurveysAIConstants.Tools.DeleteSurveyResponse, true),
        (SurveysAIConstants.Tools.RegradeSurveyVersions, true),
        (SurveysAIConstants.Tools.RetrySurveyResponseUpkeep, false),
        (SurveysAIConstants.Tools.ListBankQuestions, false),
        (SurveysAIConstants.Tools.SaveBankQuestion, false),
        (SurveysAIConstants.Tools.ChangeBankQuestions, false),
        (SurveysAIConstants.Tools.DeleteBankQuestions, true),
        (SurveysAIConstants.Tools.CreateSurveyTemplateFromSurvey, false),
        (SurveysAIConstants.Tools.ListMySurveyResponses, false),
    ];

    private static readonly string[] _recordTools = ["listRecords", "getRecord", "saveRecord", "deleteRecord"];

    public static TheoryData<string, bool> Tools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, requiresApproval) in _tools)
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
    public void Startup_NeedsTheAIAgentFeature_AndRegistersOnlyTheseTools()
    {
        var required = typeof(SurveyResponsesAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false)
            .Cast<RequireFeaturesAttribute>()
            .Single();

        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(_tools.Select(tool => tool.Name).Order(StringComparer.Ordinal), GetTools().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Agent_NamesAtMostTwentyTools_EachRegisteredHereOrElsewhereInSurveysAI()
    {
        // Arrange
        var services = new ServiceCollection();
        new SurveyResponsesAgentStartup(new PassThroughLocalizer<SurveyResponsesAgentStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        // Act
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[SurveyResponsesAgentStartup.AgentName];
        var known = GetTools().Keys
            .Concat(_recordTools)
            .Concat([SurveysAIConstants.Tools.ListSurveys, SurveysAIConstants.Tools.ImportQuestionBankFile])
            .ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.Equal("Survey Responses Agent", agent.DisplayText);
        Assert.InRange(agent.ToolNames.Count, 1, AIAgentOptions.DefaultMaxToolCount);
        Assert.All(agent.ToolNames, name => Assert.Contains(name, known));
        Assert.Contains(SurveysAIConstants.Tools.ListSurveyGradingQueue, agent.ToolNames);
        Assert.Contains(SurveysAIConstants.Tools.GradeSurveyResponse, agent.ToolNames);
        Assert.DoesNotContain(SurveysAIConstants.Tools.ListMySurveyResponses, agent.ToolNames);
        Assert.False(string.IsNullOrWhiteSpace(agent.Description));
        Assert.Contains("anonymous", agent.Instructions, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void QtiStartup_NeedsTheQtiFeature_AndRegistersTheImportTool()
    {
        var required = typeof(SurveyQtiAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false)
            .Cast<RequireFeaturesAttribute>()
            .Single();
        var services = new ServiceCollection();
        new SurveyQtiAIToolsStartup(new PassThroughLocalizer<SurveyQtiAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;

        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Contains(CrestApps.OrchardCore.Surveys.SurveysConstants.Features.Qti, required.RequiredFeatureNames);
        var tool = Assert.Single(tools.Values);
        Assert.Equal(SurveysAIConstants.Tools.ImportQuestionBankFile, tool.Name);
        Assert.Equal(SurveysAIConstants.Tools.ImportQuestionBankFile, new ImportQuestionBankFileTool().Name);
        Assert.Equal("Surveys", tool.Category);
        Assert.False(tool.RequiresApproval);
    }

    [Fact]
    public void Startup_RegistersTheQuestionBankAndSurveyTemplateKinds_AsWritable()
    {
        var services = new ServiceCollection();
        new SurveyResponsesAIToolsStartup(new PassThroughLocalizer<SurveyResponsesAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        var kinds = provider.GetRequiredService<IOptions<CrestApps.OrchardCore.AI.Records.AIRecordKindOptions>>().Value;

        Assert.True(kinds.Kinds.TryGetValue(SurveysAIConstants.RecordKinds.QuestionBank, out var bank));
        Assert.True(bank.CanWrite);
        Assert.Equal(CrestApps.OrchardCore.Surveys.SurveysPermissions.ManageQuestionBanks.Name, bank.Permission.Name);
        Assert.True(kinds.Kinds.TryGetValue(SurveysAIConstants.RecordKinds.SurveyTemplate, out var template));
        Assert.True(template.CanWrite);
        Assert.Equal(CrestApps.OrchardCore.Surveys.SurveysPermissions.ManageSurveyTemplates.Name, template.Permission.Name);
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            SurveysAIConstants.Tools.ListSurveyResponses => new ListSurveyResponsesTool(),
            SurveysAIConstants.Tools.GetSurveyResponse => new GetSurveyResponseTool(),
            SurveysAIConstants.Tools.ListSurveyGradingQueue => new ListSurveyGradingQueueTool(),
            SurveysAIConstants.Tools.GradeSurveyResponse => new GradeSurveyResponseTool(),
            SurveysAIConstants.Tools.ChangeSurveyResponseScore => new ChangeSurveyResponseScoreTool(),
            SurveysAIConstants.Tools.RegradeSurveyResponse => new RegradeSurveyResponseTool(),
            SurveysAIConstants.Tools.VoidSurveyResponse => new VoidSurveyResponseTool(),
            SurveysAIConstants.Tools.DeleteSurveyResponse => new DeleteSurveyResponseTool(),
            SurveysAIConstants.Tools.RegradeSurveyVersions => new RegradeSurveyVersionsTool(),
            SurveysAIConstants.Tools.RetrySurveyResponseUpkeep => new RetrySurveyResponseUpkeepTool(),
            SurveysAIConstants.Tools.ListBankQuestions => new ListBankQuestionsTool(),
            SurveysAIConstants.Tools.SaveBankQuestion => new SaveBankQuestionTool(),
            SurveysAIConstants.Tools.ChangeBankQuestions => new ChangeBankQuestionsTool(),
            SurveysAIConstants.Tools.DeleteBankQuestions => new DeleteBankQuestionsTool(),
            SurveysAIConstants.Tools.CreateSurveyTemplateFromSurvey => new CreateSurveyTemplateFromSurveyTool(),
            SurveysAIConstants.Tools.ListMySurveyResponses => new ListMySurveyResponsesTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools()
    {
        var services = new ServiceCollection();
        new SurveyResponsesAIToolsStartup(new PassThroughLocalizer<SurveyResponsesAIToolsStartup>()).ConfigureServices(services);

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
