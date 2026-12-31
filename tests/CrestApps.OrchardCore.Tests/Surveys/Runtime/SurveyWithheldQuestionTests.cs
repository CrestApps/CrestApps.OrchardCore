using System.Text.Json;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

/// <summary>
/// A question is hidden by a rule, and other rules then read its answer as withheld, or because no choice is carried
/// forward to it, and they read it as unanswered. The page has to tell them apart, or it hides what the server asks for.
/// </summary>
public sealed class SurveyWithheldQuestionTests
{
    private static readonly SurveyRespondentIdentity _identity = new() { UserId = "u1" };

    [Fact]
    public async Task Page_TellsAQuestionARuleHidesFromOneNothingIsCarriedForwardTo()
    {
        // Arrange
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var response = await OnSecondPageAsync(harness);

        // Act
        var page = (await harness.ResponsesAsync(responses => responses.GetPageAsync(response))).Page;

        // Assert: "why" asks for a reason when nothing is liked, so it shows.
        Assert.Equal(["liked", "return", "when"], page.HiddenQuestionIds.Order());
        Assert.Equal(["return", "when"], page.WithheldQuestionIds.Order());
    }

    [Fact]
    public async Task Evaluate_TellsAQuestionARuleHidesFromOneNothingIsCarriedForwardTo()
    {
        // Arrange
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var response = await OnSecondPageAsync(harness);

        // Act
        var hiding = await EvaluateAsync(harness, response, ("again", "no"));
        var showing = await EvaluateAsync(harness, response, ("again", "yes"));

        // Assert: with yes the rule of "return" holds, but it still has no choice to show.
        Assert.Equal(["liked", "return", "when"], hiding.HiddenQuestionIds.Order());
        Assert.Equal(["return", "when"], hiding.WithheldQuestionIds.Order());
        Assert.Equal(["liked", "return"], showing.HiddenQuestionIds.Order());
        Assert.Empty(showing.WithheldQuestionIds);
    }

    [Fact]
    public void Evaluation_IsWrittenWithTheNamesTheRunnerScriptReads()
    {
        // Arrange
        var result = new SurveyEvaluateResult
        {
            HiddenQuestionIds = ["liked", "when"],
            WithheldQuestionIds = ["when"],
            HiddenChoiceIds = { ["again"] = ["no"] },
            Texts = { ["title:again"] = "<b>Again</b>", ["choice:again:yes"] = "<b>Yes</b>" },
            Errors = { ["again"] = ["Locked."] },
        };

        // Act: only a title and a description are HTML.
        var json = JsonSerializer.Serialize(new SurveyEvaluateViewModel(result, html => html.Replace("<b>", "", StringComparison.Ordinal).Replace("</b>", "", StringComparison.Ordinal)), JsonSerializerOptions.Web);

        // Assert
        Assert.Equal("""{"ok":true,"hiddenQuestionIds":["liked","when"],"withheldQuestionIds":["when"],"hiddenChoiceIds":{"again":["no"]},"texts":{"title:again":"Again","choice:again:yes":"\u003Cb\u003EYes\u003C/b\u003E"},"errors":{"again":["Locked."]}}""", json);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("a", true)]
    public async Task Page_LetsTheBrowserDecideACarryingQuestion_OnlyWhenItHasAChoiceToShow(string visited, bool inBrowser)
    {
        // Arrange: the rule of "return" reads this page only, but doesn't know that nothing is carried forward.
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var response = await OnSecondPageAsync(harness, visited);

        // Act
        var page = (await harness.ResponsesAsync(responses => responses.GetPageAsync(response))).Page;

        // Assert
        Assert.Equal(inBrowser, page.ClientRules.ContainsKey("q:return"));
        Assert.Equal(!inBrowser, page.ServerRuleKeys.Contains("q:return"));
        Assert.Contains("q:why", page.ClientRules.Keys);
    }

    private static async Task<SurveyResponse> OnSecondPageAsync(RuntimeTestHarness harness, string visited = null)
    {
        var liked = RuntimeSurveys.Choice("liked");
        liked.ChoicesFrom = "visited";
        liked.ChoicesFromMode = ChoicesFromMode.Selected;

        var why = RuntimeSurveys.Text("why", required: true);
        why.Visibility = RuntimeSurveys.ShowWhen("liked", ConditionOperator.IsEmpty);

        var when = RuntimeSurveys.Text("when");
        when.Visibility = RuntimeSurveys.ShowWhen("again", ConditionOperator.Is, "yes");

        var back = RuntimeSurveys.Choice("return");
        back.ChoicesFrom = "visited";
        back.ChoicesFromMode = ChoicesFromMode.Selected;
        back.Visibility = RuntimeSurveys.ShowWhen("again", ConditionOperator.Is, "yes");

        var survey = await harness.PublishAsync(RuntimeSurveys.Definition(
            RuntimeSurveys.Page("p1", RuntimeSurveys.Choice("visited", "a", "b")),
            RuntimeSurveys.Page("p2", liked, why, RuntimeSurveys.Choice("again", "yes", "no"), when, back)));
        var started = await harness.StartAsync(survey, _identity.UserId);
        var moved = await harness.PostAsync(started.Response, _identity, SurveyPageDirection.Next, visited is null ? [] : [("visited", visited)]);

        Assert.Equal("p2", moved.Response.CurrentPageId);

        return moved.Response;
    }

    private static Task<SurveyEvaluateResult> EvaluateAsync(RuntimeTestHarness harness, SurveyResponse response, params (string Key, string Value)[] fields)
        => harness.ResponsesAsync(responses => responses.EvaluateAsync(new EvaluatePageRequest
        {
            ResponseId = response.ItemId,
            Identity = _identity,
            Form = RuntimeTestHarness.Form(fields),
        }));
}
