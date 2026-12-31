using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

/// <summary>
/// The path a branch takes: the answers of the pages it skips no longer count when its target page is chosen.
/// </summary>
public sealed class SurveySkippedAnswerPathTests
{
    private static readonly SurveyRespondentIdentity _identity = new() { UserId = "u1" };

    [Theory]
    [InlineData(VisibilityMode.ShowWhen, "p4")]
    [InlineData(VisibilityMode.HideWhen, "p3")]
    public async Task Next_ToATargetPageASkippedAnswerShowedOrHid_ReadsOnlyTheAnswersThatStay(VisibilityMode mode, string expected)
    {
        // Arrange: p3 follows q2, on the page the respondent answered, left with Back and now skips.
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var survey = await harness.PublishAsync(Skipping(new SurveyVisibility { Mode = mode, Rule = Is("q2", "yes") }));
        var response = await BackOnFirstPageAsync(harness, survey);

        // Act
        var next = await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q1", "skip"));
        var stored = await harness.FindAsync(response.ItemId);

        // Assert
        Assert.True(next.Succeeded, next.Error.ToString());
        Assert.Equal(expected, stored.CurrentPageId);
        Assert.Equal(["p1", expected], stored.PagePath);
        Assert.Equal(["q1"], stored.Answers.Keys);
    }

    [Fact]
    public async Task Next_ToATargetPageACalculatedVariableShowed_ReadsTheVariableWithoutTheSkippedAnswer()
    {
        // Arrange
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var definition = Skipping(RuntimeSurveys.ShowWhen("var:taste", ConditionOperator.Is, "yes"));
        definition.Variables.Add(new SurveyVariable { Name = "taste", Kind = VariableKind.Calculated, Formula = "[q2]" });
        var survey = await harness.PublishAsync(definition);
        var response = await BackOnFirstPageAsync(harness, survey);

        // Act
        await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q1", "skip"));
        var stored = await harness.FindAsync(response.ItemId);

        // Assert
        Assert.Equal(["p1", "p4"], stored.PagePath);
    }

    [Fact]
    public async Task Next_PastAHiddenTargetPageWithAnAnswer_ReadsTheVariableWithoutThatAnswerToo()
    {
        // Arrange: p4 shows by a variable that reads q3, on p3, which q2 on the skipped p2 showed.
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var definition = Skipping(RuntimeSurveys.ShowWhen("q2", ConditionOperator.Is, "yes"));
        definition.Variables.Add(new SurveyVariable { Name = "why", Kind = VariableKind.Calculated, Formula = "[q3]" });
        definition.Pages[3].Visibility = RuntimeSurveys.ShowWhen("var:why", ConditionOperator.Is, "sweet");
        definition.Pages.Add(RuntimeSurveys.Page("p5", RuntimeSurveys.Text("q5")));
        var survey = await harness.PublishAsync(definition);
        var response = (await harness.StartAsync(survey, "u1")).Response;
        response = (await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q1", "stay"))).Response;
        response = (await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q2", "yes"))).Response;
        response = (await harness.PostAsync(response, _identity, SurveyPageDirection.Back, ("q3", "sweet"))).Response;
        response = (await harness.PostAsync(response, _identity, SurveyPageDirection.Back, ("q2", "yes"))).Response;

        // Act
        await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q1", "skip"));
        var stored = await harness.FindAsync(response.ItemId);

        // Assert
        Assert.Equal(["p1", "p5"], stored.PagePath);
        Assert.Equal(["q1"], stored.Answers.Keys);
    }

    [Fact]
    public async Task Next_WhenADroppedAnswerShowedALaterPageByAVariable_ReadsTheVariableWithoutIt()
    {
        // Arrange: q1 "stay" shows p2, whose q2 shows p3 by a variable; no branch is involved.
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var page2 = RuntimeSurveys.Page("p2", RuntimeSurveys.Choice("q2", "yes", "no"));
        page2.Visibility = RuntimeSurveys.ShowWhen("q1", ConditionOperator.Is, "stay");
        var page3 = RuntimeSurveys.Page("p3", RuntimeSurveys.Text("q3"));
        page3.Visibility = RuntimeSurveys.ShowWhen("var:taste", ConditionOperator.Is, "yes");
        var definition = RuntimeSurveys.Definition(RuntimeSurveys.Page("p1", RuntimeSurveys.Choice("q1", "stay", "skip")), page2, page3, RuntimeSurveys.Page("p4", RuntimeSurveys.Text("q4")));
        definition.Variables.Add(new SurveyVariable { Name = "taste", Kind = VariableKind.Calculated, Formula = "[q2]" });
        var survey = await harness.PublishAsync(definition);
        var response = await BackOnFirstPageAsync(harness, survey);

        // Act
        await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q1", "skip"));
        var stored = await harness.FindAsync(response.ItemId);

        // Assert
        Assert.Equal(["p1", "p4"], stored.PagePath);
        Assert.Equal(["q1"], stored.Answers.Keys);
    }

    [Fact]
    public async Task Deadline_AfterABranchPastAnAnsweredPage_LeavesOutThePageThatAnswerShowed()
    {
        // Arrange
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var survey = await harness.PublishAsync(Timed(Skipping(RuntimeSurveys.ShowWhen("q2", ConditionOperator.Is, "yes"))));
        var response = await BackOnFirstPageAsync(harness, survey);
        await SaveAsync(harness, response, ("q1", "skip"));

        // Act
        var stored = await SubmitAtDeadlineAsync(harness, response);

        // Assert
        Assert.Equal(["p4"], stored.UnreachedPagePath);
        Assert.Equal(["q1"], stored.Answers.Keys);
    }

    // p1: q1 "skip" jumps to p3, "stay" goes on to p2 (q2); p4 follows p3, which shows or hides by the visibility.
    private static SurveyDefinition Skipping(SurveyVisibility visibility)
    {
        var page1 = RuntimeSurveys.Page("p1", RuntimeSurveys.Choice("q1", "stay", "skip"));
        page1.Branches.Add(new SurveyBranch { Id = "b1", Rule = Is("q1", "skip"), TargetKind = BranchTargetKind.Page, TargetId = "p3" });

        var page3 = RuntimeSurveys.Page("p3", RuntimeSurveys.Text("q3"));
        page3.Visibility = visibility;

        return RuntimeSurveys.Definition(page1, RuntimeSurveys.Page("p2", RuntimeSurveys.Choice("q2", "yes", "no")), page3, RuntimeSurveys.Page("p4", RuntimeSurveys.Text("q4")));
    }

    private static SurveyDefinition Timed(SurveyDefinition definition)
    {
        definition.Timing.TimeLimitMinutes = 5;
        definition.Timing.GraceSeconds = 0;

        return definition;
    }

    // Answers p1 "stay" and p2 "yes", then goes back to p1.
    private static async Task<SurveyResponse> BackOnFirstPageAsync(RuntimeTestHarness harness, Survey survey)
    {
        var response = (await harness.StartAsync(survey, "u1")).Response;
        var onPage2 = (await harness.PostAsync(response, _identity, SurveyPageDirection.Next, ("q1", "stay"))).Response;
        var back = (await harness.PostAsync(onPage2, _identity, SurveyPageDirection.Back, ("q2", "yes"))).Response;

        Assert.Equal("p1", back.CurrentPageId);
        Assert.Equal("yes", back.Answers["q2"].Values[0]);

        return back;
    }

    private static Task<SurveySaveResult> SaveAsync(RuntimeTestHarness harness, SurveyResponse response, params (string Name, string Value)[] answers)
        => harness.ResponsesAsync(responses => responses.SaveAsync(new SavePageRequest
        {
            ResponseId = response.ItemId,
            Identity = _identity,
            PageId = response.CurrentPageId,
            Form = RuntimeTestHarness.Form(answers),
        }));

    private static async Task<SurveyResponse> SubmitAtDeadlineAsync(RuntimeTestHarness harness, SurveyResponse response)
    {
        harness.Clock.UtcNow = RuntimeTestHarness.Now.AddMinutes(6);
        await harness.ResponsesAsync(responses => responses.SubmitAtDeadlineAsync(response.ItemId));

        return await harness.FindAsync(response.ItemId);
    }

    private static ConditionRule Is(string source, string value)
        => new() { Conditions = [new Condition { Source = source, Operator = ConditionOperator.Is, Values = [value] }] };
}
