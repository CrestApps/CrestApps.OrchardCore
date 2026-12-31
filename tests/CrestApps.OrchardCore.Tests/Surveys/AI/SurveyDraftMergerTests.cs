using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls.FillInBlanks;
using CrestApps.OrchardCore.Surveys.Core.Controls.LongText;
using CrestApps.OrchardCore.Surveys.Core.Controls.SingleChoice;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// The pages a model wrote bring their quotas, scoring and translations with them, and what is left out is reported.
/// </summary>
public sealed class SurveyDraftMergerTests
{
    [Fact]
    public void Append_AddsQuotas_WhoseRulesAndEndingsReadTheNewPages()
    {
        // Arrange
        var draft = Draft();
        var added = Added();
        added.Endings.Add(new SurveyEnding { Id = "e1", Name = "full", Title = "We have enough", Outcome = EndingOutcome.ScreenedOut, IsDefault = true });
        added.Quotas.Add(new SurveyQuota { Id = "k1", Name = "daily", Limit = 40, Action = QuotaAction.ScreenOut, EndingId = "e1", Rule = Is("q1", "c1") });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Empty(result.NotAdded);
        Assert.Equal(["everyone", "daily"], draft.Quotas.Select(item => item.Name));

        var question = draft.Pages[1].Questions[0];
        var quota = draft.Quotas[1];
        var condition = Assert.Single(quota.Rule.Conditions);
        Assert.Equal((question.Id, question.Choices[0].Id), (condition.Source, Assert.Single(condition.Values)));

        // The model made its ending the default one, but the quota leads to it, so it is added beside the draft's own.
        var ending = Assert.Single(draft.Endings, item => item.Name == "full");
        Assert.Equal(ending.Id, quota.EndingId);
        Assert.False(ending.IsDefault);
    }

    [Theory]
    [InlineData("k-all", "everyone", 100, 1, false)]
    [InlineData("k-all", null, 0, 1, false)]
    [InlineData("k9", "Everyone", 100, 1, false)]
    [InlineData("k-all", "everyone", 250, 1, true)]
    [InlineData("k9", "everyone", 250, 2, false)]
    public void Append_WithAQuotaTheDraftHas_KeepsTheDraftsOwn(string id, string name, int limit, int count, bool reported)
    {
        // Arrange
        var draft = Draft();
        var added = Added();
        added.Quotas.Add(new SurveyQuota { Id = id, Name = name, Limit = limit, Action = QuotaAction.ScreenOut, EndingId = "e-thanks" });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Equal(count, draft.Quotas.Count);
        Assert.Equal(("k-all", 100), (draft.Quotas[0].Id, draft.Quotas[0].Limit));
        Assert.Equal(count, draft.Quotas.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(reported, result.NotAdded.Count > 0);
    }

    [Fact]
    public void Append_WithTwoQuestionsWhoseChoicesShareIds_KeepsTheRightAnswerAndTheRulesOfEach()
    {
        // Arrange: a model numbers the choices of every question c1, c2.
        var draft = Draft();
        var added = Added();
        var brand = added.Pages[0].Questions[0];
        brand.Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["c1"] };
        added.Pages[0].Questions.Add(new SurveyQuestion { Id = "q2", Name = "q_taste", ControlType = "SingleChoice", Title = "Which taste?", Choices = [new SurveyChoice { Id = "c1", Text = "Mild" }, new SurveyChoice { Id = "c2", Text = "Strong" }] });
        added.Pages.Add(new SurveyPage { Id = "p2", Name = "more", Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = Is("q1", "c1") }, Questions = [new SurveyQuestion { Id = "q3", Name = "q_more", ControlType = "LongText", Title = "Why?" }] });

        // Act
        SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        var condition = Assert.Single(draft.Pages[2].Visibility.Rule.Conditions);
        Assert.Equal([brand.Choices[0].Id], brand.Scoring.CorrectChoiceIds);
        Assert.Equal((brand.Id, brand.Choices[0].Id), (condition.Source, Assert.Single(condition.Values)));
    }

    [Fact]
    public void Append_TakesTheScoringOfAQuiz()
    {
        // Arrange: the model numbers its categories like its choices, which must not be mixed up.
        var draft = Draft();
        var added = Added();
        added.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 70 };
        added.ScoreCategories.Add(new ScoreCategory { Id = "c1", Name = "brands", Title = "Brands" });
        added.ScoreCategories.Add(new ScoreCategory { Id = "c2", Name = "Taste" });
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = 70, Label = "Expert" });

        var first = added.Pages[0].Questions[0];
        first.Scoring = new SurveyQuestionScoring { CategoryId = "c1", CorrectChoiceIds = ["c1"] };
        added.Pages[0].Questions.Add(new SurveyQuestion { Id = "q2", Name = "q_taste", Scoring = new SurveyQuestionScoring { CategoryId = "c2" } });
        added.Pages[0].Questions.Add(new SurveyQuestion { Id = "q3", Name = "q_more", Scoring = new SurveyQuestionScoring { CategoryId = "s-taste" } });
        added.Endings.Add(new SurveyEnding { Id = "e1", Name = "expert", Condition = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = new ConditionRule { Groups = [Is("score:c1", "5")] } } });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Empty(result.NotAdded);
        Assert.True(draft.Scoring.Enabled);
        Assert.Equal(70, draft.Scoring.PassMarkPercent);
        Assert.Equal("Expert", Assert.Single(draft.ScoreBands).Label);
        Assert.Equal(["taste", "brands"], draft.ScoreCategories.Select(category => category.Name));

        var brands = draft.ScoreCategories[1].Id;
        var questions = draft.Pages[1].Questions;
        Assert.Equal([brands, "s-taste", "s-taste"], questions.Select(question => question.Scoring.CategoryId));
        Assert.Equal(questions[0].Choices[0].Id, Assert.Single(questions[0].Scoring.CorrectChoiceIds));
        Assert.NotEqual(brands, questions[0].Choices[0].Id);
        Assert.Equal("score:" + brands, draft.Endings[^1].Condition.Rule.Groups[0].Conditions[0].Source);
    }

    [Fact]
    public void Append_OfAQuizToASurveyThatIsNotScored_KeepsTheScoringSettingsItsAuthorChose()
    {
        // Arrange: a survey that is not scored may still give feedback on each answer.
        var draft = Draft();
        draft.Scoring = new SurveyScoringSettings { FeedbackMode = FeedbackMode.Immediate, DefaultPoints = 2 };
        var added = Added();
        added.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 70, DefaultPoints = 5 };

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.True(draft.Scoring.Enabled);
        Assert.Equal((FeedbackMode.Immediate, 70m, 2m), (draft.Scoring.FeedbackMode, draft.Scoring.PassMarkPercent, draft.Scoring.DefaultPoints));
        Assert.Equal(["the scoring settings"], result.NotAdded);
    }

    [Theory]
    [InlineData("Thank you", false)]
    [InlineData("Thanks! Your score follows", true)]
    public void Append_WithADefaultEndingNothingLeadsTo_SaysWhenItsTextsAreLeftOut(string title, bool reported)
    {
        // Arrange
        var draft = Draft();
        var added = Added();
        added.Endings.Clear();
        added.Endings.Add(new SurveyEnding { Id = "e1", Name = "thank_you", Title = title, IsDefault = true });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Equal("Thank you", Assert.Single(draft.Endings).Title);
        Assert.Equal(reported ? ["another title, message, address or condition for the ending thanks"] : [], result.NotAdded);
    }

    [Fact]
    public void Append_OfAQuizToASurveyThatIsNotScored_GivesItsOwnQuestionsWithoutAKeyNoPoints()
    {
        // Arrange: nobody could pass a quiz whose opinion questions count 0 out of 1.
        var draft = Draft();
        var blanks = new SurveyQuestion { Id = "q-blanks", Name = "q_blanks", ControlType = "FillInBlanks" };
        blanks.SetSettings(new FillInBlanksSettings { Text = "Coffee is a [[drink]]." });
        draft.Pages[0].Questions.AddRange(
        [
            new SurveyQuestion { Id = "q-opinion", Name = "q_opinion", ControlType = "SingleChoice" },
            new SurveyQuestion { Id = "q-comment", Name = "q_comment", ControlType = "LongText", Scoring = null },
            new SurveyQuestion { Id = "q-known", Name = "q_known", ControlType = "SingleChoice", Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["c-yes"] } },
            new SurveyQuestion { Id = "q-graded", Name = "q_graded", ControlType = "LongText", Scoring = new SurveyQuestionScoring { Points = 3 } },
            blanks,
        ]);
        var added = Added();
        added.Scoring.Enabled = true;

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.True(result.MadeScored);
        Assert.Equal([null, 0m, 0m, null, 3m, null], draft.Pages[0].Questions.Select(question => question.Scoring?.Points));
        Assert.Equal(0, draft.Pages[1].Questions[0].Scoring.Points);
        Assert.Equal(["q_brand"], result.WithoutPoints);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Append_ToAScoredSurvey_GivesNewQuestionsWithoutPointsOrAKeyNoPoints(bool wasScored)
    {
        // Arrange: a written answer that counts waits for a grader, so nobody would have a result until then.
        var draft = Draft();
        draft.Scoring.Enabled = wasScored;
        var added = Added();
        added.Scoring.Enabled = !wasScored;
        added.Pages[0].Questions[0].Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["c1"] };
        added.Pages[0].Questions.AddRange(
        [
            new SurveyQuestion { Id = "q2", Name = "q_comment", ControlType = "LongText" },
            new SurveyQuestion { Id = "q3", Name = "q_essay", ControlType = "LongText", Scoring = new SurveyQuestionScoring { Points = 5 } },
            new SurveyQuestion { Id = "q4", Name = "q_opinion", ControlType = "SingleChoice", Scoring = null },
            new SurveyQuestion { Id = "q5", Name = "q_story", ControlType = "LongText", Scoring = new SurveyQuestionScoring { AcceptedAnswers = ["A story"] } },
        ]);

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Equal([null, 0m, 5m, 0m, 0m], draft.Pages[1].Questions.Select(question => question.Scoring?.Points));
        Assert.Equal(["q_comment", "q_opinion", "q_story"], result.WithoutPoints);
        Assert.Empty(result.NotAdded);
    }

    [Fact]
    public void Append_ToASurveyThatIsNotScored_LeavesThePointsOfNewQuestions()
    {
        // Arrange
        var draft = Draft();

        // Act
        var result = SurveyDraftMerger.Append(draft, Added(), Registry());

        // Assert
        Assert.Null(draft.Pages[1].Questions[0].Scoring?.Points);
        Assert.Empty(result.WithoutPoints);
    }

    [Theory]
    [InlineData(80, null, true, false)]
    [InlineData(80, true, true, false)]
    [InlineData(80, false, true, true)]
    [InlineData(30, null, false, false)]
    [InlineData(30, true, false, true)]
    public void Append_WithABandAboveOneOfTheDraft_KeepsWhoPasses(int minPercent, bool? passing, bool expected, bool reported)
    {
        // Arrange: a band decides who passes from its own percent on.
        var draft = Draft();
        draft.Scoring.Enabled = true;
        draft.ScoreBands.Add(new ScoreBand { Id = "b-fail", MinPercent = 0, Label = "Failed", Passing = false });
        draft.ScoreBands.Add(new ScoreBand { Id = "b-pass", MinPercent = 60, Label = "Passed", Passing = true });
        var added = Added();
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = minPercent, Label = "Expert", Passing = passing });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Equal("Expert", SurveyPassRule.FindBand(draft, minPercent + 1).Label);
        Assert.Equal(expected, SurveyPassRule.Decide(draft, minPercent + 1));
        Assert.Equal(reported ? [$"whether a score from {minPercent} percent on passes"] : [], result.NotAdded);
    }

    [Fact]
    public void Append_WithABandWhereThePassMarkDecides_KeepsThePassMark()
    {
        // Arrange
        var draft = Draft();
        draft.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 60 };
        var added = Added();
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = 0, Label = "Beginner", Passing = false });
        added.ScoreBands.Add(new ScoreBand { Id = "b2", MinPercent = 80, Label = "Expert", Passing = true });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert: a score from 80 percent on passes either way, so only the first band is reported.
        Assert.Equal([false, true, true], new[] { 50m, 70m, 90m }.Select(percent => SurveyPassRule.Decide(draft, percent)));
        Assert.Equal(["whether a score from 0 percent on passes"], result.NotAdded);
    }

    [Fact]
    public void Append_WithBandsThatAgreeWithThePassMark_ReportsNothing()
    {
        // Arrange
        var draft = Draft();
        draft.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 60 };
        var added = Added();
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = 0, Label = "Beginner", Passing = false });
        added.ScoreBands.Add(new ScoreBand { Id = "b2", MinPercent = 60, Label = "Expert", Passing = true });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Empty(result.NotAdded);
        Assert.Equal([false, true], new[] { 59m, 60m }.Select(percent => SurveyPassRule.Decide(draft, percent)));
    }

    [Fact]
    public void Append_OfAQuizToASurveyThatIsNotScored_KeepsWhoPassesByTheBandsItHas()
    {
        // Arrange: its author wrote the band before turning scoring on.
        var draft = Draft();
        draft.ScoreBands.Add(new ScoreBand { Id = "b-pass", MinPercent = 60, Label = "Passed", Passing = true });
        var added = Added();
        added.Scoring.Enabled = true;
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = 80, Label = "Expert" });
        added.ScoreBands.Add(new ScoreBand { Id = "b2", MinPercent = 0, Label = "Beginner", Passing = false });

        // Act
        SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Equal([false, true, true], new[] { 50m, 70m, 90m }.Select(percent => SurveyPassRule.Decide(draft, percent)));
    }

    [Fact]
    public void Append_OfAQuizToASurveyThatIsNotScored_TakesWhichBandsPass()
    {
        // Arrange: nobody has a result yet.
        var draft = Draft();
        var added = Added();
        added.Scoring.Enabled = true;
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = 50, Label = "Expert", Passing = true });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.True(Assert.Single(draft.ScoreBands).Passing);
        Assert.Empty(result.NotAdded);
    }

    [Fact]
    public void Append_OfAQuizToAQuiz_LeavesThePointsOfItsQuestions()
    {
        // Arrange
        var draft = Draft();
        draft.Scoring.Enabled = true;
        draft.Pages[0].Questions.Add(new SurveyQuestion { Id = "q-comment", Name = "q_comment", ControlType = "LongText" });
        var added = Added();
        added.Scoring.Enabled = true;

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.False(result.MadeScored);
        Assert.Null(draft.Pages[0].Questions[1].Scoring.Points);
    }

    [Fact]
    public void Append_WithAQuotaAndABandNumberedLikeAQuestionAndAChoice_KeepsWhatRulesAndKeysRead()
    {
        // Arrange
        var draft = Draft();
        var added = Added();
        added.Scoring.Enabled = true;
        added.Pages[0].Questions[0].Scoring.CorrectChoiceIds = ["c1"];
        added.Pages[0].Branches.Add(new SurveyBranch { Id = "c2", TargetKind = BranchTargetKind.Ending, TargetId = "e-thanks", Rule = Is("q1", "c2") });
        added.Quotas.Add(new SurveyQuota { Id = "q1", Name = "brand", Limit = 40, Rule = Is("q1", "c1") });
        added.ScoreBands.Add(new ScoreBand { Id = "c1", MinPercent = 50, Label = "Good" });

        // Act
        SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        var question = draft.Pages[1].Questions[0];
        var counted = Assert.Single(draft.Quotas[1].Rule.Conditions);
        Assert.Equal((question.Id, question.Choices[0].Id), (counted.Source, Assert.Single(counted.Values)));
        Assert.Equal(question.Choices[0].Id, Assert.Single(question.Scoring.CorrectChoiceIds));

        var left = Assert.Single(Assert.Single(draft.Pages[1].Branches).Rule.Conditions);
        Assert.Equal((question.Id, question.Choices[1].Id), (left.Source, Assert.Single(left.Values)));
    }

    [Fact]
    public void Append_ToASurveyWithItsOwnSettings_KeepsThem_AndSaysWhatWasLeftOut()
    {
        // Arrange
        var draft = Draft();
        draft.Introduction = "<p>Hello</p>";
        draft.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 60 };
        draft.ScoreBands.Add(new ScoreBand { Id = "b-pass", MinPercent = 60, Label = "Passed" });

        var added = Added();
        added.Introduction = "<p>Welcome</p>";
        added.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 80 };
        added.ScoreBands.Add(new ScoreBand { Id = "b1", MinPercent = 60, Label = "Expert" });
        added.ScoreBands.Add(new ScoreBand { Id = "b2", MinPercent = 90, Label = "Master" });
        added.Timing.TimeLimitMinutes = 10;

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Equal(["a second score band that starts at 60 percent", "the scoring settings", "the introduction", "the timing settings"], result.NotAdded);
        Assert.Equal(("<p>Hello</p>", 60m), (draft.Introduction, draft.Scoring.PassMarkPercent));
        Assert.Null(draft.Timing.TimeLimitMinutes);
        Assert.Equal(["Passed", "Master"], draft.ScoreBands.Select(band => band.Label));
    }

    [Theory]
    [InlineData(null, null, false, false)]
    [InlineData("Thank you", null, false, false)]
    [InlineData("We have enough people", null, false, true)]
    [InlineData(null, "<p>Come back next week.</p>", false, true)]
    [InlineData(null, null, true, true)]
    public void Append_WithAnEndingTheDraftHas_KeepsTheDraftsOwn_AndSaysWhatWasLeftOut(string title, string message, bool conditional, bool reported)
    {
        // Arrange
        var draft = Draft();
        var added = Added();
        added.Endings.Add(new SurveyEnding
        {
            Id = "e-thanks",
            Name = "thanks",
            Title = title,
            Message = message,
            Condition = conditional ? new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = Is("q1", "c1") } : new SurveyVisibility(),
        });
        added.Pages[0].Branches.Add(new SurveyBranch { Id = "b1", TargetKind = BranchTargetKind.Ending, TargetId = "e-thanks", Rule = Is("q1", "c2") });

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        var ending = Assert.Single(draft.Endings);
        Assert.Equal(("Thank you", null, VisibilityMode.Always), (ending.Title, ending.Message, ending.Condition.Mode));
        Assert.Equal("e-thanks", Assert.Single(draft.Pages[1].Branches).TargetId);
        Assert.Equal(reported ? ["another title, message, address or condition for the ending thanks"] : [], result.NotAdded);
    }

    [Fact]
    public void Append_WithTheSettingsTheDraftHas_LeavesNothingOut()
    {
        // Arrange: a quiz says it is scored on every part of it.
        var draft = Draft();
        draft.Scoring = new SurveyScoringSettings { Enabled = true, PassMarkPercent = 60 };
        var added = Added();
        added.Title = "Another title";
        added.Scoring = new SurveyScoringSettings { Enabled = true };

        // Act
        var result = SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        Assert.Empty(result.NotAdded);
        Assert.Equal(60, draft.Scoring.PassMarkPercent);
    }

    [Fact]
    public void Append_AddsTheTranslationsOfTheNewPagesOnly()
    {
        // Arrange
        var draft = Draft();
        draft.Translations["fr"] = new Dictionary<string, string> { [SurveyTextKeys.PageTitle("p-screening")] = "Sélection" };

        var added = Added();
        added.Translations["FR"] = new Dictionary<string, string>
        {
            [SurveyTextKeys.SurveyTitle] = "Autre titre",
            [SurveyTextKeys.PageTitle("p-screening")] = "Autre page",
            [SurveyTextKeys.QuestionTitle("q1")] = "Quelle marque ?",
            [SurveyTextKeys.Choice("q1", "c1")] = "Tous les jours",
            ["title:unknown"] = "Rien",
        };

        // Act
        SurveyDraftMerger.Append(draft, added, Registry());

        // Assert
        var question = draft.Pages[1].Questions[0];
        var texts = Assert.Single(draft.Translations).Value;
        Assert.Equal("Sélection", texts[SurveyTextKeys.PageTitle("p-screening")]);
        Assert.Equal("Quelle marque ?", texts[SurveyTextKeys.QuestionTitle(question.Id)]);
        Assert.Equal("Tous les jours", texts[SurveyTextKeys.Choice(question.Id, question.Choices[0].Id)]);
        Assert.Equal(3, texts.Count);
    }

    private static SurveyControlRegistry Registry()
        => new(Options.Create(ControlOptions()), [Mock.Of<ISurveyControlHandler>(handler => handler.ControlType == "LongText")], [new SingleChoiceScorer(), new LongTextScorer(), new FillInBlanksScorer()], []);

    private static SurveyControlOptions ControlOptions()
    {
        var options = new SurveyControlOptions();
        options.Controls["LongText"] = new SurveyControlDescriptor { Name = "LongText", Capabilities = SurveyControlCapabilities.Answerable | SurveyControlCapabilities.Scorable | SurveyControlCapabilities.ManuallyGraded };

        return options;
    }

    private static ConditionRule Is(string source, string value)
        => new() { Conditions = [new Condition { Source = source, Operator = ConditionOperator.Is, Values = [value] }] };

    private static SurveyDefinition Draft()
        => new()
        {
            Title = "Coffee",
            Pages = [new SurveyPage { Id = "p-screening", Name = "page_1", Title = "Screening", Questions = [new SurveyQuestion { Id = "q-drinks", Name = "q_drinks", ControlType = "Boolean", Title = "Do you drink coffee?" }] }],
            Endings = [new SurveyEnding { Id = "e-thanks", Name = "thanks", Title = "Thank you", IsDefault = true }],
            ScoreCategories = [new ScoreCategory { Id = "s-taste", Name = "taste", Title = "Taste" }],
            Quotas = [new SurveyQuota { Id = "k-all", Name = "everyone", Limit = 100, Action = QuotaAction.ScreenOut, EndingId = "e-thanks" }],
        };

    private static SurveyDefinition Added()
        => new()
        {
            Title = "Coffee",
            Pages =
            [
                new SurveyPage
                {
                    Id = "p1",
                    Name = "brands",
                    Questions = [new SurveyQuestion { Id = "q1", Name = "q_brand", ControlType = "SingleChoice", Title = "Which brand?", Choices = [new SurveyChoice { Id = "c1", Text = "Daily Grind" }, new SurveyChoice { Id = "c2", Text = "Roast House" }] }],
                },
            ],
        };
}
