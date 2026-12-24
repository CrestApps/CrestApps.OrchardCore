using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls.MultipleChoice;
using CrestApps.OrchardCore.Surveys.Core.Controls.Ranking;
using CrestApps.OrchardCore.Surveys.Core.Controls.SingleChoice;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

/// <summary>
/// A scored question with carried-forward choices names its right answer with the texts of the choices it carries, and a
/// Ranking is scored against the right order of the items the respondent could rank: a rule can hide some, and a
/// carried-forward Ranking offers only the items the earlier answer allows.
/// </summary>
public sealed class SurveyCarriedAndHiddenScoringTests
{
    private static readonly SurveyRespondentIdentity _identity = new() { UserId = "u1" };

    [Fact]
    public async Task Check_OfACarriedForwardQuestion_GivesTheRightAnswerAsTheTextOfTheChoiceItCarries()
    {
        // Arrange: q2 carries q1's choices (Apples, Bananas) forward; Bananas is right.
        await using var harness = await CreateHarnessAsync();
        var source = new SurveyQuestion
        {
            Id = "q1",
            Name = "q1",
            Title = "q1",
            ControlType = SurveyControlNames.MultipleChoice,
            Choices = [new SurveyChoice { Id = "a", Value = "a", Text = "Apples" }, new SurveyChoice { Id = "b", Value = "b", Text = "Bananas" }],
        };
        var carried = new SurveyQuestion
        {
            Id = "q2",
            Name = "q2",
            Title = "q2",
            ControlType = SurveyControlNames.SingleChoice,
            ChoicesFrom = "q1",
            ChoicesFromMode = ChoicesFromMode.All,
            Scoring = new SurveyQuestionScoring { Points = 2, CorrectChoiceIds = ["b"] },
        };
        var definition = RuntimeSurveys.Definition(RuntimeSurveys.Page("p1", source, carried));
        definition.Scoring.Enabled = true;
        definition.Scoring.FeedbackMode = FeedbackMode.Immediate;
        definition.Review.During = ReviewShows.RightAnswers | ReviewShows.Feedback;

        var survey = await harness.PublishAsync(definition);
        var response = (await harness.StartAsync(survey, "u1")).Response;

        // Act
        var check = await harness.ResponsesAsync(responses => responses.CheckAnswerAsync(new CheckAnswerRequest
        {
            ResponseId = response.ItemId,
            Identity = _identity,
            QuestionId = "q2",
            Form = RuntimeTestHarness.Form(("q2", "a")),
        }));

        // Assert
        Assert.True(check.Succeeded, check.Error + " " + string.Join(", ", check.Errors));
        Assert.False(check.Feedback.Correct);
        Assert.Equal("Bananas", check.Feedback.RightAnswer);
    }

    [Fact]
    public async Task Score_OfARankingWithAHiddenItem_GivesAllPointsForTheItemsShownInTheirRightOrder()
    {
        // Arrange: the key is A, B, C; B shows only when q0 is "yes", and q0 is unanswered, so the respondent ranks A and C.
        var ranking = Ranking("q1", ("a", "A"), ("b", "B"), ("c", "C"));
        ranking.Choices[1].Visibility = RuntimeSurveys.ShowWhen("q0", ConditionOperator.Is, "yes");
        ranking.Scoring = new SurveyQuestionScoring { Points = 3, CorrectChoiceIds = ["a", "b", "c"] };

        var definition = Quiz(RuntimeSurveys.Page("p1", RuntimeSurveys.Text("q0"), ranking));
        var response = Completed(("q1", ["a", "c"]));

        // Act
        var scored = await ScoreAsync(definition, response);

        // Assert
        Assert.Equal(3m, scored.Score);
        Assert.Equal(3m, scored.MaxScore);
    }

    [Fact]
    public async Task Score_OfACarriedForwardRankingWithNoKey_ScoresTheDesignedOrderOfTheItemsItCarries()
    {
        // Arrange: q1 ranks the choices picked in q0 (A and C of A, B, C), in the designed order of q0's choices.
        var picks = RuntimeSurveys.Choice("q0", "a", "b", "c");
        var ranking = Ranking("q1");
        ranking.ChoicesFrom = "q0";
        ranking.ChoicesFromMode = ChoicesFromMode.Selected;
        ranking.Scoring = new SurveyQuestionScoring { Points = 3 };

        var definition = Quiz(RuntimeSurveys.Page("p1", picks, ranking));
        var right = Completed(("q0", ["a", "c"]), ("q1", ["a", "c"]));
        var wrong = Completed(("q0", ["a", "c"]), ("q1", ["c", "a"]));

        // Act
        var scoredRight = await ScoreAsync(definition, right);
        var scoredWrong = await ScoreAsync(definition, wrong);

        // Assert
        Assert.Equal(3m, scoredRight.Score);
        Assert.Equal(0m, scoredWrong.Score);
    }

    private static async Task<SurveyResponse> ScoreAsync(SurveyDefinition definition, SurveyResponse response)
    {
        await using var harness = await CreateHarnessAsync();

        return await harness.RunAsync(async services =>
        {
            var engine = services.GetRequiredService<ISurveyScoringEngine>();
            await engine.PrepareAsync();
            engine.Score(definition, response);

            return response;
        });
    }

    private static Task<RuntimeTestHarness> CreateHarnessAsync()
        => RuntimeTestHarness.CreateAsync(services =>
        {
            var capabilities = SurveyControlCapabilities.Answerable | SurveyControlCapabilities.UsesChoices | SurveyControlCapabilities.ConditionSource;

            services.AddSurveyControl<SingleChoiceControlHandler>(SurveyControlNames.SingleChoice, descriptor => descriptor.Capabilities = capabilities);
            services.AddSurveyControl<MultipleChoiceControlHandler>(SurveyControlNames.MultipleChoice, descriptor => descriptor.Capabilities = capabilities);
            services.AddSurveyControl<RankingControlHandler>(SurveyControlNames.Ranking, descriptor => descriptor.Capabilities = capabilities);
            services.AddSurveyControlScorer<SingleChoiceScorer>();
            services.AddSurveyControlScorer<RankingScorer>();
            services.AddScoped<ISurveyScoringEngine, SurveyScoringEngine>();
        });

    private static SurveyQuestion Ranking(string id, params (string Id, string Text)[] items)
        => new()
        {
            Id = id,
            Name = id,
            Title = id,
            ControlType = SurveyControlNames.Ranking,
            Choices = [.. items.Select(item => new SurveyChoice { Id = item.Id, Value = item.Id, Text = item.Text })],
        };

    private static SurveyDefinition Quiz(params SurveyPage[] pages)
    {
        var definition = RuntimeSurveys.Definition(pages);
        definition.Scoring.Enabled = true;

        return definition;
    }

    private static SurveyResponse Completed(params (string QuestionId, string[] Values)[] answers)
    {
        var response = new SurveyResponse { Status = SurveyResponseStatus.Completed };

        foreach (var (questionId, values) in answers)
        {
            response.Answers[questionId] = new SurveyAnswer { Values = [.. values] };
        }

        return response;
    }
}
