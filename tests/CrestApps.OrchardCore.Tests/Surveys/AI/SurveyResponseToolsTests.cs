using System.Text.Json;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// listSurveyResponses, getSurveyResponse, voidSurveyResponse, deleteSurveyResponse and retrySurveyResponseUpkeep: the
/// responses page's permission, filters and anonymity rules through the shared SurveyResponseList.
/// </summary>
public sealed class SurveyResponseToolsTests : IAsyncLifetime
{
    private SurveyResponsesToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyResponsesToolHarness.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task ListSurveyResponses_RefusesACallerWhoIsNotSignedIn()
    {
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyResponsesTool(), _harness.Services(session, signedIn: false), """{ "survey": "quiz" }""");

        Assert.Equal("This tool works only for a signed-in person.", result);
    }

    [Fact]
    public async Task ListSurveyResponses_RefusesWithoutTheRightToViewResponses()
    {
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyResponsesTool(), _harness.Services(session), """{ "survey": "quiz" }""");

        Assert.StartsWith("Nothing was listed: the user isn't allowed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSurveyResponses_OfAnIdentifiedSurvey_ListsNumbersAndTimes()
    {
        // Arrange
        _harness.Operations.Add(SurveyOperation.ViewResponses);
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(
            SurveyResponsesToolHarness.Response("a", "quiz", minutes: 1),
            SurveyResponsesToolHarness.Response("b", "quiz", SurveyResponseStatus.Abandoned, minutes: 2));
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyResponsesTool(), _harness.Services(session), """{ "survey": "quiz", "status": "Completed" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal(1, document.RootElement.GetProperty("count").GetInt32());
        var row = Assert.Single(document.RootElement.GetProperty("responses").EnumerateArray());
        Assert.Equal("a", row.GetProperty("id").GetString());
        Assert.Equal("R-a", row.GetProperty("label").GetString());
        Assert.Equal("Guest", row.GetProperty("respondent").GetString());
        Assert.True(row.GetProperty("needsGrading").GetBoolean());
    }

    [Fact]
    public async Task ListSurveyResponses_OfAnAnonymousSurveyBelowItsMinimum_ListsNothing()
    {
        // Arrange
        _harness.Operations.Add(SurveyOperation.ViewResponses);
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("a", "anon", userId: "kim"));
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyResponsesTool(), _harness.Services(session), """{ "survey": "anon" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Empty(document.RootElement.GetProperty("responses").EnumerateArray());
        Assert.Contains("at least 5", document.RootElement.GetProperty("note").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("kim", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSurveyResponses_OfAnAnonymousSurvey_NamesNobody_AndShowsDaysOnly()
    {
        // Arrange: five responses of named users under a minimum of five (the site's floor).
        _harness.Operations.Add(SurveyOperation.ViewResponses);
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        await _harness.SaveResponsesAsync(new[] { "kim", "lee", "sam", "ann", "bob" }
            .Select((user, index) => SurveyResponsesToolHarness.Response(((char)('a' + index)).ToString(), "anon", userId: user, minutes: index))
            .ToArray());
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new ListSurveyResponsesTool(), _harness.Services(session), """{ "survey": "anon" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        var rows = document.RootElement.GetProperty("responses").EnumerateArray().ToList();
        Assert.Equal(5, rows.Count);
        Assert.All(rows, row => Assert.Equal("Anonymous", row.GetProperty("respondent").GetString()));
        Assert.All(rows, row => Assert.Equal("2026-11-10", row.GetProperty("completed").GetString()));
        Assert.DoesNotContain("R-a", result, StringComparison.Ordinal);
        Assert.DoesNotContain("kim", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSurveyResponse_OfAnAnonymousSurveyTooFewAreLike_IsRefused()
    {
        _harness.Operations.Add(SurveyOperation.ViewResponses);
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("a", "anon", userId: "kim"));
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new GetSurveyResponseTool(), _harness.Services(session), """{ "responseId": "a" }""");

        Assert.StartsWith("Nothing was read: this survey is anonymous", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSurveyResponse_RefusesWithoutTheRightToViewResponses()
    {
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("a", "quiz"));
        await using var session = _harness.Store.OpenSession();

        var result = await SurveyResponsesToolHarness.InvokeAsync(new GetSurveyResponseTool(), _harness.Services(session), """{ "responseId": "a" }""");

        Assert.StartsWith("Nothing was read: the user isn't allowed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSurveyResponse_ReadsTheAnswersScoreAndGradingState()
    {
        // Arrange
        _harness.Operations.Add(SurveyOperation.ViewResponses);
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("a", "quiz"));
        await using var session = _harness.Store.OpenSession();

        // Act
        var result = await SurveyResponsesToolHarness.InvokeAsync(new GetSurveyResponseTool(), _harness.Services(session), """{ "responseId": "a" }""");

        // Assert
        using var document = JsonDocument.Parse(result);
        var root = document.RootElement;
        Assert.Equal("Pending", root.GetProperty("grading").GetString());
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        var answers = root.GetProperty("answers").EnumerateArray().ToList();
        Assert.Equal(["q1", "essay"], answers.Select(answer => answer.GetProperty("questionId").GetString()));
        Assert.True(answers[1].GetProperty("needsGrading").GetBoolean());
        Assert.False(root.GetProperty("mayVoidOrDelete").GetBoolean());
        Assert.True(root.TryGetProperty("notice", out _));
    }

    [Fact]
    public async Task VoidSurveyResponse_NeedsAReason_AndLeavesTheUsersOwnResponseAlone()
    {
        // Arrange
        _harness.Operations.Add(SurveyOperation.DeleteResponses);
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(
            SurveyResponsesToolHarness.Response("mine", "quiz", SurveyResponseStatus.Abandoned, userId: "grader"),
            SurveyResponsesToolHarness.Response("theirs", "quiz", SurveyResponseStatus.Abandoned));
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);

        // Act
        var withoutReason = await SurveyResponsesToolHarness.InvokeAsync(new VoidSurveyResponseTool(), services, """{ "survey": "quiz", "responseIds": ["theirs"] }""");
        var result = await SurveyResponsesToolHarness.InvokeAsync(new VoidSurveyResponseTool(), services, """{ "survey": "quiz", "responseIds": ["mine", "theirs"], "reason": "Spam" }""");

        // Assert
        Assert.Equal("Nothing was voided: say why the responses are voided.", withoutReason);
        using var document = JsonDocument.Parse(result);
        Assert.Equal(["theirs"], document.RootElement.GetProperty("voided").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(["mine"], document.RootElement.GetProperty("leftAsTheyWere").EnumerateArray().Select(item => item.GetString()));
        _harness.Responses.Verify(service => service.VoidAsync("theirs", "grader", "Spam", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteSurveyResponse_RefusesWithoutTheRightToDeleteResponses_AndDeletesWithIt()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("theirs", "quiz", SurveyResponseStatus.Abandoned));
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);

        // Act
        var refused = await SurveyResponsesToolHarness.InvokeAsync(new DeleteSurveyResponseTool(), services, """{ "survey": "quiz", "responseIds": ["theirs"] }""");
        _harness.Operations.Add(SurveyOperation.DeleteResponses);
        var result = await SurveyResponsesToolHarness.InvokeAsync(new DeleteSurveyResponseTool(), services, """{ "survey": "quiz", "responseIds": ["theirs"] }""");

        // Assert
        Assert.StartsWith("Nothing was deleted: the user isn't allowed", refused, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(result);
        Assert.Equal(["theirs"], document.RootElement.GetProperty("deleted").EnumerateArray().Select(item => item.GetString()));
        _harness.Responses.Verify(service => service.DeleteAsync("theirs", "grader", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RetrySurveyResponseUpkeep_RefusesWithoutThePermission_AndSaysWhenNothingIsStuck()
    {
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("a", "quiz"));
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);

        var refused = await SurveyResponsesToolHarness.InvokeAsync(new RetrySurveyResponseUpkeepTool(), services, """{ "survey": "quiz" }""");
        _harness.Operations.Add(SurveyOperation.RetryUpkeep);
        var nothing = await SurveyResponsesToolHarness.InvokeAsync(new RetrySurveyResponseUpkeepTool(), services, """{ "survey": "quiz" }""");

        Assert.StartsWith("Nothing was retried: the user isn't allowed", refused, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was retried: background upkeep is not stuck", nothing, StringComparison.Ordinal);
    }
}
