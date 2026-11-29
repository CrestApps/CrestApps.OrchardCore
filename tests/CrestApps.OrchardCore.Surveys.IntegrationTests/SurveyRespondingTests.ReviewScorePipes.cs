using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// The respondent's review pipes the score into question texts only when the review at that moment shows the score.
/// </summary>
public sealed partial class SurveyRespondingTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task Review_PipesTheScoreIntoQuestionTexts_OnlyWhenTheReviewShowsIt(bool reviewShowsScore, bool essayToGrade, bool expectScore)
    {
        // Arrange: a quiz whose question title pipes the score; the review right after shows the answers, and the score
        // only when asked to. An essay left to grade keeps the score back until it is graded.
        var title = "Review score " + reviewShowsScore + essayToGrade;
        var (surveyId, questionId, token) = await PublishAsync(title, definition =>
        {
            definition.Pages[0].Questions.Add(new SurveyQuestion
            {
                Id = "q2",
                Name = "pick",
                ControlType = SurveyControlNames.SingleChoice,
                Title = "Pick one (you scored {score} of {percent} percent)",
                Choices = [new SurveyChoice { Id = "a", Value = "a", Text = "A" }, new SurveyChoice { Id = "b", Value = "b", Text = "B" }],
                Scoring = new SurveyQuestionScoring { Points = 1, CorrectChoiceIds = ["a"] },
            });

            if (essayToGrade)
            {
                definition.Pages[0].Questions.Add(new SurveyQuestion
                {
                    Id = "q3",
                    Name = "essay",
                    ControlType = SurveyControlNames.LongText,
                    Title = "Explain",
                    Scoring = new SurveyQuestionScoring { Points = 1 },
                });
            }

            definition.Scoring.Enabled = true;
            definition.Scoring.ShowScoreToRespondent = true;
            definition.Review.ImmediatelyAfter = reviewShowsScore ? ReviewShows.Responses | ReviewShows.Score : ReviewShows.Responses;
        });
        var pick = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId)).Draft.Pages[0].Questions.Single(question => question.Name == "pick"));
        var more = new List<(string Name, string Value)> { ($"q.{pick.Id}", pick.Choices.Single(choice => choice.Value == "a").Id) };

        if (essayToGrade)
        {
            var essay = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId)).Draft.Pages[0].Questions.Single(question => question.Name == "essay"));
            more.Add(($"q.{essay.Id}", "Because."));
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        var (browser, _) = CreateBrowser();

        using (browser)
        {
            var responsePath = await CompleteAsync(browser, token, questionId, "Fine", more.ToArray());

            // Act
            var review = await browser.GetStringAsync(responsePath + "/review", cancellationToken);

            // Assert
            Assert.Contains("Pick one (you scored", review, StringComparison.Ordinal);

            if (expectScore)
            {
                // The comment question counts a point too, so one right answer of two is 50 percent.
                Assert.Contains("Pick one (you scored 1 of 50 percent)", review, StringComparison.Ordinal);
            }
            else
            {
                Assert.Contains("Pick one (you scored  of  percent)", review, StringComparison.Ordinal);
            }
        }
    }
}
