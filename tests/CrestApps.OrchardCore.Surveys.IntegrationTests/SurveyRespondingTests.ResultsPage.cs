using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// The totals respondents see: each choice's share of the people who answered the question, a question with
/// carried-forward choices listed with the choices it carries, and "results after answering" for a respondent with many
/// responses.
/// </summary>
public sealed partial class SurveyRespondingTests
{
    [Fact]
    public async Task Results_ShowEachChoiceOutOfThePeopleWhoAnswered_AndCarriedForwardChoices()
    {
        // Arrange: a multi-select question; two respondents pick A and B, one picks A only. A second question carries
        // the first question's choices forward.
        var (surveyId, questionId, token) = await PublishAsync("Results shares", definition =>
        {
            definition.Pages[0].Questions.Add(new SurveyQuestion
            {
                Id = "q2",
                Name = "picks",
                ControlType = SurveyControlNames.MultipleChoice,
                Title = "Pick any",
                Choices = [new SurveyChoice { Id = "a", Value = "a", Text = "Apples" }, new SurveyChoice { Id = "b", Value = "b", Text = "Bananas" }],
            });
            definition.Pages.Add(new SurveyPage
            {
                Id = "p2",
                Name = "page_2",
                Title = "Page 2",
                Questions =
                [
                    new SurveyQuestion
                    {
                        Id = "q3",
                        Name = "favorite",
                        ControlType = SurveyControlNames.SingleChoice,
                        Title = "Favorite of those",
                        ChoicesFrom = "q2",
                    },
                ],
            });
            definition.Review.ResultsVisibility = ResultsVisibility.Always;
        });
        var picks = await _fixture.InTenantAsync(async services => (await services.GetRequiredService<ISurveyManager>().FindByIdAsync(surveyId)).Draft.Pages[0].Questions.Single(question => question.Name == "picks"));
        var apples = picks.Choices.Single(choice => choice.Value == "a").Id;
        var bananas = picks.Choices.Single(choice => choice.Value == "b").Id;
        var cancellationToken = TestContext.Current.CancellationToken;

        foreach (var chosen in new string[][] { [apples, bananas], [apples, bananas], [apples] })
        {
            var (browser, _) = CreateBrowser();

            using (browser)
            {
                await CompleteTwoPagesAsync(browser, token, questionId, [.. chosen.Select(id => ($"q.{picks.Id}", id))]);
            }
        }

        var (viewer, _) = CreateBrowser();

        using (viewer)
        {
            // Act
            var results = await viewer.GetStringAsync($"s/{token}/results", cancellationToken);

            // Assert: three people answered; all three chose Apples and two chose Bananas.
            Assert.Contains("100% (3)", results, StringComparison.Ordinal);
            Assert.Contains("66.7% (2)", results, StringComparison.Ordinal);
            Assert.Contains("Favorite of those", results, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Results_AfterAnswering_ShowForASignedInRespondentWithMoreThanAPageOfNewerResponses()
    {
        // Arrange: the respondent completed this survey, then 500 responses of another survey (a page of the old lookup).
        var (surveyId, _, token) = await PublishAsync("Results after many", definition => definition.Review.ResultsVisibility = ResultsVisibility.AfterAnswer);
        var (otherId, _, _) = await PublishAsync("Results filler");
        var userId = await _fixture.InTenantAsync(services => SurveysSiteFixture.CreateUserAsync(services, "results-many"));

        await _fixture.InTenantAsync(async services =>
        {
            var store = services.GetRequiredService<SurveyResponseStore>();
            var started = DateTime.UtcNow.AddDays(-2);

            await store.CreateAsync(Completed(surveyId, userId, started));

            for (var index = 0; index < SurveysConstants.PageSize; index++)
            {
                await store.CreateAsync(Completed(otherId, userId, started.AddMinutes(index + 1)));
            }

            return true;
        });

        using var respondent = await _fixture.CreateClientAsync("results-many");

        // Act
        var results = await respondent.GetStringAsync($"s/{token}/results", TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain(ResultsUnavailable, results, StringComparison.Ordinal);
    }

    // Starts a response on a public link, answers the first page (its required text question and more) and finishes on
    // the second.
    private static async Task CompleteTwoPagesAsync(HttpClient browser, string token, string questionId, params (string Name, string Value)[] more)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var responsePath = await PostStartAsync(browser, token);
        var page = await browser.GetStringAsync(responsePath, cancellationToken);
        var first = new MultipartFormDataContent
        {
            { new StringContent(SurveysSiteFixture.Token(page)), "__RequestVerificationToken" },
            { new StringContent(PageId(page)), "pageId" },
            { new StringContent("next"), "direction" },
            { new StringContent("Fine"), $"q.{questionId}" },
        };

        foreach (var (name, value) in more)
        {
            first.Add(new StringContent(value), name);
        }

        Assert.Equal(System.Net.HttpStatusCode.Redirect, (await browser.PostAsync(responsePath, first, cancellationToken)).StatusCode);

        page = await browser.GetStringAsync(responsePath, cancellationToken);
        var last = new MultipartFormDataContent
        {
            { new StringContent(SurveysSiteFixture.Token(page)), "__RequestVerificationToken" },
            { new StringContent(PageId(page)), "pageId" },
            { new StringContent("finish"), "direction" },
        };

        Assert.Equal(System.Net.HttpStatusCode.Redirect, (await browser.PostAsync(responsePath, last, cancellationToken)).StatusCode);
    }

    private static SurveyResponse Completed(string surveyId, string userId, DateTime startedUtc)
        => new()
        {
            SurveyId = surveyId,
            VersionNumber = 1,
            UserId = userId,
            Status = SurveyResponseStatus.Completed,
            StartedUtc = startedUtc,
            CompletedUtc = startedUtc.AddMinutes(1),
            LastActivityUtc = startedUtc.AddMinutes(1),
            ModifiedUtc = startedUtc.AddMinutes(1),
        };
}
