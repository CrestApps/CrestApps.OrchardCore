using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// listSurveyGradingQueue, gradeSurveyResponse, changeSurveyResponseScore, regradeSurveyResponse and
/// regradeSurveyVersions follow the grading page: the grading queue's right to grade, the shared SurveyGradingRules, and
/// the score change checks for a score already given.
/// </summary>
public sealed class SurveyGradingToolsTests : IAsyncLifetime
{
    private SurveyResponsesToolHarness _harness;

    public async ValueTask InitializeAsync()
    {
        _harness = await SurveyResponsesToolHarness.CreateAsync();
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("r1", "quiz", userId: "kim"));
    }

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task ListSurveyGradingQueue_RefusesAUserWhoMayNotGrade()
    {
        _harness.CanGrade = false;
        await using var session = _harness.Store.OpenSession();

        var all = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyGradingQueueTool(), _harness.Services(session));
        var one = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyGradingQueueTool(), _harness.Services(session), """{ "survey": "quiz" }""");

        Assert.Equal("Nothing was listed: the user isn't allowed to grade survey responses.", all);
        Assert.StartsWith("Nothing was listed: the user isn't allowed to grade the responses of the survey", one, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSurveyGradingQueue_ListsTheQueueWithTheQuestionsToGrade()
    {
        // Arrange
        var response = await _harness.LoadAsync("r1");
        _harness.Queue
            .Setup(queue => queue.ListAsync(It.IsAny<ClaimsPrincipal>(), "quiz", 0, 25, It.IsAny<CancellationToken>()))
            .ReturnsAsync((1, (IReadOnlyList<SurveyResponse>)[response]));
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyGradingQueueTool(), _harness.Services(session), """{ "survey": "quiz" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        var row = Assert.Single(document.RootElement.GetProperty("responses").EnumerateArray());
        Assert.Equal("r1", row.GetProperty("responseId").GetString());
        Assert.Equal(1, row.GetProperty("questionsToGrade").GetInt32());
        Assert.Equal("quiz", row.GetProperty("survey").GetString());
    }

    [Fact]
    public async Task GradeSurveyResponse_WithoutGrades_ReadsTheQuestionsAndSavesNothing()
    {
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new GradeSurveyResponseTool(), _harness.Services(session), """{ "responseId": "r1" }""");

        using var document = JsonDocument.Parse(result);
        Assert.False(document.RootElement.GetProperty("graded").GetBoolean());
        var questions = document.RootElement.GetProperty("questions").EnumerateArray().ToList();
        Assert.Equal(["q1", "essay"], questions.Select(question => question.GetProperty("questionId").GetString()));
        Assert.True(questions[1].GetProperty("needsGrading").GetBoolean());
        Assert.Equal(4m, questions[1].GetProperty("maxPoints").GetDecimal());
        Assert.Equal(GradingStatus.Pending, (await _harness.LoadAsync("r1")).Grading);
    }

    [Fact]
    public async Task GradeSurveyResponse_RefusesTheUsersOwnResponse()
    {
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new GradeSurveyResponseTool(), _harness.Services(session, userId: "kim"), """{ "responseId": "r1", "grades": [{ "questionId": "essay", "points": 3 }] }""");

        Assert.Equal("Nothing was graded: this is the user's own response. Someone else must grade it.", result);
        Assert.Equal(GradingStatus.Pending, (await _harness.LoadAsync("r1")).Grading);
    }

    [Fact]
    public async Task GradeSurveyResponse_RefusesAUserWhoMayNotGrade()
    {
        _harness.CanGrade = false;
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new GradeSurveyResponseTool(), _harness.Services(session), """{ "responseId": "r1", "grades": [{ "questionId": "essay", "points": 3 }] }""");

        Assert.StartsWith("Nothing was graded: the user isn't allowed to grade", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GradeSurveyResponse_SavesThePoints_AndRecordsOnlyTheAssistantsProposalsAsAIAssisted()
    {
        // Arrange: the assistant proposes the essay's points; the person dictates q1's (unchanged).
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new GradeSurveyResponseTool(), _harness.Services(session), """
            { "responseId": "r1", "feedback": "Well done", "grades": [
              { "questionId": "essay", "points": 3, "comment": "Clear" },
              { "questionId": "q1", "points": 2, "suggestedByAssistant": false } ] }
            """);

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.True(document.RootElement.GetProperty("graded").GetBoolean());
        Assert.Equal(["essay"], document.RootElement.GetProperty("aiAssisted").EnumerateArray().Select(item => item.GetString()));

        var response = await _harness.LoadAsync("r1");
        Assert.Equal(GradingStatus.Graded, response.Grading);
        Assert.Equal(5m, response.Score);
        Assert.Equal("Clear", response.Answers["essay"].GraderComment);
        Assert.Equal("Well done", response.Feedback);
        Assert.True(response.Answers["essay"].AIAssisted);
        Assert.False(response.Answers["q1"].AIAssisted);
        Assert.Equal("grader", response.GradedBy);
    }

    [Fact]
    public async Task GradeSurveyResponse_ChangingAGivenScore_NeedsTheRightToChangeScores()
    {
        // Arrange: q1 already has its automatic 2 points.
        _harness.AllowsScoreChanges = false;
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new GradeSurveyResponseTool(), _harness.Services(session), """{ "responseId": "r1", "grades": [{ "questionId": "q1", "points": 0 }] }""");

        // Assert
        Assert.StartsWith("Nothing was graded: these points change a score that was already given", result, StringComparison.Ordinal);
        Assert.Equal(2m, (await _harness.LoadAsync("r1")).Answers["q1"].Score);
    }

    [Fact]
    public async Task ChangeSurveyResponseScore_NeedsTheRightToChangeScores_AndAReason()
    {
        // Arrange: grade the response first.
        await using (var grading = _harness.Store.OpenSession())
        {
            await SurveyResponsesToolHarness.InvokeAsync(new GradeSurveyResponseTool(), _harness.Services(grading), """{ "responseId": "r1", "grades": [{ "questionId": "essay", "points": 3 }] }""");
        }

        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);

        // Act
        _harness.AllowsScoreChanges = false;
        var refused = await SurveyResponsesToolHarness.InvokeAsync(new ChangeSurveyResponseScoreTool(), services, """{ "responseId": "r1", "score": 6, "reason": "Appeal" }""");
        _harness.AllowsScoreChanges = true;
        var noReason = await SurveyResponsesToolHarness.InvokeAsync(new ChangeSurveyResponseScoreTool(), services, """{ "responseId": "r1", "score": 6 }""");
        var changed = await SurveyResponsesToolHarness.InvokeAsync(new ChangeSurveyResponseScoreTool(), services, """{ "responseId": "r1", "score": 6, "reason": "Appeal" }""");

        // Assert
        Assert.StartsWith("Nothing was changed: the user isn't allowed to change given scores", refused, StringComparison.Ordinal);
        Assert.Equal("Nothing was changed: say why the score changes.", noReason);
        Assert.Contains("\"changed\":true", changed, StringComparison.Ordinal);

        var response = await _harness.LoadAsync("r1");
        Assert.Equal(6m, response.Score);
        Assert.Equal("Appeal", response.ScoreHistory[^1].Reason);
    }

    [Fact]
    public async Task RegradeSurveyResponse_ScoresTheResponseAgain()
    {
        // Arrange: the key of q1 now gives 1 point.
        _harness.Versions.Versions["quiz-v1"].Definition.Pages[0].Questions[0].Scoring.Points = 1;
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new RegradeSurveyResponseTool(), _harness.Services(session), """{ "responseId": "r1", "reason": "Key fix" }""");

        // Assert
        Assert.Contains("\"scored\":true", result, StringComparison.Ordinal);
        Assert.Equal(1m, (await _harness.LoadAsync("r1")).Answers["q1"].Score);
    }

    [Fact]
    public async Task RegradeSurveyVersions_RefusesAGraderWithAResponseInTheVersion_AndRegradesOtherwise()
    {
        // Arrange
        _harness.Permissions.Add(SurveysPermissions.GradeSurveyResponses.Name);
        await using var session = _harness.Store.OpenSession();

        // Act
        var own = await SurveyResponsesToolHarness.InvokeAsync(new RegradeSurveyVersionsTool(), _harness.Services(session, userId: "kim"), """{ "survey": "quiz", "versions": [1], "reason": "Key fix" }""");
        var result = await SurveyResponsesToolHarness.InvokeAsync(new RegradeSurveyVersionsTool(), _harness.Services(session), """{ "survey": "quiz", "versions": [1], "reason": "Key fix" }""");

        // Assert
        Assert.Equal("Nothing was scored again: the user has a response in one of these versions. Someone else must score them again.", own);
        using var document = JsonDocument.Parse(result);
        Assert.Equal(1, document.RootElement.GetProperty("scoredAgain").GetInt32());
    }

    [Fact]
    public async Task RegradeSurveyVersions_RefusesWithoutTheRightToGradeTheSurvey()
    {
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new RegradeSurveyVersionsTool(), _harness.Services(session), """{ "survey": "quiz", "versions": [1], "reason": "Key fix" }""");

        Assert.StartsWith("Nothing was scored again: the user isn't allowed", result, StringComparison.Ordinal);
    }
}
