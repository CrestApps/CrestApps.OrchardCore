using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning.AI;
using CrestApps.OrchardCore.Learning.AI.Services;
using CrestApps.OrchardCore.Learning.AI.Tools;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Assessments.AITools;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Xapi;
using CrestApps.OrchardCore.Learning.Xapi.AITools;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Grading;

/// <summary>
/// The grading tools are registered on their modules' features behind the AI Agent feature, with Title Case titles and
/// approval on grading and returning work; grade scales are a writable kind; learning-grading-agent carries 18 tools; and
/// the score suggestion only suggests, for a grader with Use scoring help.
/// </summary>
public sealed class GradingRegistrationTests
{
    public static TheoryData<string, bool> CourseworkTools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, requiresApproval, _) in CourseworkToolsTests.Tools)
            {
                data.Add(name, requiresApproval);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(CourseworkTools))]
    public void CourseworkTool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Act
        var tools = GetTools(typeof(CrestApps.OrchardCore.Learning.Coursework.AIToolsStartup));

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, CourseworkToolsTests.Tools.Single(candidate => candidate.Name == toolName).Create().Name);
    }

    [Fact]
    public void Startups_RegisterTheGradingToolsOnTheirFeatures_BehindTheAIAgentFeature()
    {
        // Act
        var queue = GetTools(typeof(CrestApps.OrchardCore.Learning.Assessments.AIToolsStartup));
        var gradebook = GetTools(typeof(GradebookAIToolsStartup));
        var statements = GetTools(typeof(CrestApps.OrchardCore.Learning.Xapi.AIToolsStartup));
        var suggestion = GetTools(typeof(GradingAIToolsStartup));
        var coursework = GetTools(typeof(CrestApps.OrchardCore.Learning.Coursework.AIToolsStartup));

        // Assert
        Assert.Equal([ListGradingQueueTool.TheName], queue.Keys);
        Assert.Equal([GetCourseGradebookTool.TheName], gradebook.Keys);
        Assert.Equal([GetLearningStatementTool.TheName, ListLearningStatementsTool.TheName], statements.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([SuggestSubmissionScoreTool.TheName], suggestion.Keys);
        Assert.Equal(8, coursework.Count);
        Assert.All(queue.Values.Concat(gradebook.Values).Concat(statements.Values).Concat(suggestion.Values), tool =>
        {
            Assert.Equal("Learning", tool.Category);
            Assert.False(tool.RequiresApproval);
        });

        Assert.Equal(AssessmentsConstants.Features.Assessments, GetFeatures(typeof(CrestApps.OrchardCore.Learning.Assessments.AIToolsStartup)).Feature);
        Assert.Equal(AssessmentsConstants.Features.Gradebook, GetFeatures(typeof(GradebookAIToolsStartup)).Feature);
        Assert.Equal(XapiConstants.Features.LearningRecordStore, GetFeatures(typeof(CrestApps.OrchardCore.Learning.Xapi.AIToolsStartup)).Feature);
        Assert.Equal(CourseworkConstants.Feature, GetFeatures(typeof(CrestApps.OrchardCore.Learning.Coursework.AIToolsStartup)).Feature);
        Assert.Equal(LearningAIConstants.Features.Authoring, GetFeatures(typeof(GradingAIToolsStartup)).Feature);
        Assert.Contains(CourseworkConstants.Feature, GetFeatures(typeof(GradingAIToolsStartup)).Required);

        foreach (var startup in new[]
        {
            typeof(CrestApps.OrchardCore.Learning.Assessments.AIToolsStartup),
            typeof(GradebookAIToolsStartup),
            typeof(CrestApps.OrchardCore.Learning.Assessments.AIAgentStartup),
            typeof(CrestApps.OrchardCore.Learning.Xapi.AIToolsStartup),
            typeof(CrestApps.OrchardCore.Learning.Coursework.AIToolsStartup),
            typeof(GradingAIToolsStartup),
        })
        {
            Assert.Contains(AIFeatureIds.Agent, GetFeatures(startup).Required);
        }
    }

    [Fact]
    public void GradeScaleKind_IsWritable_WithManageGradeScales()
    {
        // Act
        var kind = Assert.Single(GetKinds(typeof(GradebookAIToolsStartup)).Values);

        // Assert
        Assert.Equal(GradeScaleRecordKind.Name, kind.Name);
        Assert.Equal(typeof(GradeScale), kind.RecordType);
        Assert.True(kind.CanWrite);
        Assert.Equal(AssessmentPermissions.ManageGradeScales.Name, kind.Permission.Name);
        Assert.False(string.IsNullOrWhiteSpace(kind.Description));
    }

    [Fact]
    public void LearningGradingAgent_CarriesTheGradingTools_TheSurveysQuizTools_AndTheRecordTools()
    {
        // Act
        var agent = GetAgents(typeof(CrestApps.OrchardCore.Learning.Assessments.AIAgentStartup))[CrestApps.OrchardCore.Learning.Assessments.AIAgentStartup.AgentName];

        // Assert
        Assert.Equal("learning-grading-agent", agent.Name);
        Assert.Equal("Learning Grading Agent", agent.DisplayText);
        Assert.Equal(18, agent.ToolNames.Count);
        Assert.Equal(AssessmentsConstants.Features.Assessments, GetFeatures(typeof(CrestApps.OrchardCore.Learning.Assessments.AIAgentStartup)).Feature);

        foreach (var name in new[]
        {
            ListGradingQueueTool.TheName, GetCourseGradebookTool.TheName, SuggestSubmissionScoreTool.TheName,
            ListLearningStatementsTool.TheName, GetLearningStatementTool.TheName,
            "listCourseworkSubmissions", "getCourseworkSubmission", "gradeCourseworkSubmission", "returnCourseworkSubmission", "startCourseworkSignOff",
            "listSurveyGradingQueue", "gradeSurveyResponse", "grantSurveyAccommodation", "listSurveyAccommodations",
            "listRecords", "getRecord", "saveRecord", "deleteRecord",
        })
        {
            Assert.Contains(name, agent.ToolNames);
        }

        Assert.Contains("gradeScale", agent.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SuggestSubmissionScore_SuggestsForAGrader_RecordsTheHelp_AndGradesNothing()
    {
        // Arrange
        var completer = new Mock<ILearningAICompleter>();
        completer
            .Setup(service => service.CompleteAsync(LearningAIConstants.Templates.ScoreEssay, It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("""{ "points": 72, "feedback": "Good structure; cite your sources." }""");
        await using var h = await CourseworkToolsTests.CreateAsync(configureServices: services =>
        {
            services.AddSingleton(completer.Object);
            services.AddScoped<EssayScoringAssistant>();
        });
        await h.EnrollAsync("ann", CourseworkToolsTests.Course);
        var submitted = await h.SubmitAsync("ann", CourseworkToolsTests.Work, "My essay");
        var grader = User("gina", AssessmentPermissions.GradeAssessments.Name, LearningAIPermissions.UseScoringHelp.Name);

        // Act
        var anonymous = await InvokeAsync(h.Inner.Harness, new SuggestSubmissionScoreTool(), Anonymous, new() { ["submissionId"] = submitted.Submission.ItemId });
        var withoutHelp = await InvokeAsync(h.Inner.Harness, new SuggestSubmissionScoreTool(), User("gina", AssessmentPermissions.GradeAssessments.Name), new() { ["submissionId"] = submitted.Submission.ItemId });
        var notGrader = await InvokeAsync(h.Inner.Harness, new SuggestSubmissionScoreTool(), User("eve", LearningAIPermissions.UseScoringHelp.Name), new() { ["submissionId"] = submitted.Submission.ItemId });
        var suggestion = Parse(await InvokeAsync(h.Inner.Harness, new SuggestSubmissionScoreTool(), grader, new() { ["submissionId"] = submitted.Submission.ItemId }));
        var stored = await h.FindAsync(submitted.Submission.ItemId);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.Equal(LearningToolBase.Denied(LearningAIPermissions.UseScoringHelp), withoutHelp);
        Assert.StartsWith("Nothing was suggested: no submission", Assert.IsType<string>(notGrader), StringComparison.Ordinal);
        Assert.Equal(72, suggestion.GetProperty("points").GetDecimal());
        Assert.Equal("Good structure; cite your sources.", suggestion.GetProperty("feedback").GetString());
        Assert.Equal(global::CrestApps.OrchardCore.Learning.Coursework.Models.SubmissionStatus.Submitted, stored.Status);
        Assert.Null(stored.Score);
        Assert.Equal("gina", stored.ScoringHelpGivenTo);
    }
}
