using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// summarizeSurveyAnswers goes through the Summarize page's service with its rules: View responses on the survey, a
/// written question by code or id (listed when missing or wrong), nothing summarized while an anonymous survey has too
/// few answers (and no count given), and the summary labeled as drawn from untrusted respondent text.
/// </summary>
public sealed class SummarizeSurveyAnswersToolTests
{
    private readonly Survey _survey = new() { ItemId = "survey1", Name = "feedback", Title = "Feedback", Access = new SurveyAccessSettings { Anonymity = AnonymityMode.Identified } };
    private readonly Mock<ISurveysAICompleter> _completer = new();
    private readonly List<string> _inputs = [];
    private bool _canRead = true;
    private IReadOnlyList<string> _answers = ["More practice", "Shorter videos", "Great course"];

    public SummarizeSurveyAnswersToolTests()
    {
        _completer.Setup(service => service.CompleteAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string _, IDictionary<string, object> _, string text, CancellationToken _) => _inputs.Add(text))
            .ReturnsAsync("People want more practice.");
    }

    [Fact]
    public async Task ByCode_SummarizesTheQuestion_AndLabelsTheSummaryUntrusted()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback", ["question"] = "q_change" });

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal("People want more practice.", document.RootElement.GetProperty("summary").GetString());
        Assert.Equal(SummarizeSurveyAnswersTool.SummaryNotice, document.RootElement.GetProperty("notice").GetString());
        Assert.Equal(3, document.RootElement.GetProperty("answersRead").GetInt32());
        Assert.Contains("untrusted", document.RootElement.GetProperty("notice").GetString(), StringComparison.Ordinal);
        Assert.Single(_inputs);
    }

    [Fact]
    public async Task WithoutAQuestion_ListsTheWrittenQuestions_AndAsksTheModelNothing()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback" });

        // Assert
        Assert.StartsWith("Nothing was summarized", result, StringComparison.Ordinal);
        Assert.Contains("q_change (What should change?)", result, StringComparison.Ordinal);
        Assert.DoesNotContain("q_rating", result, StringComparison.Ordinal);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task AChoiceQuestion_IsNotAWrittenQuestion()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback", ["question"] = "q_rating" });

        // Assert
        Assert.StartsWith("Nothing was summarized", result, StringComparison.Ordinal);
        Assert.Contains("q_change", result, StringComparison.Ordinal);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task AnAnonymousSurveyWithTooFewAnswers_IsNotSummarized_AndTheCountIsNotGiven()
    {
        // Arrange: two answers under a minimum group size of five.
        _survey.Access = new SurveyAccessSettings { Anonymity = AnonymityMode.Anonymous, MinimumGroupSize = 5 };
        _answers = ["Too long", "Too short"];

        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback", ["question"] = "q1" });

        // Assert
        Assert.StartsWith("Nothing was summarized", result, StringComparison.Ordinal);
        Assert.Contains("too few answers", result, StringComparison.Ordinal);
        Assert.DoesNotContain("2", result, StringComparison.Ordinal);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task AnUnknownCulture_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback", ["question"] = "q1", ["culture"] = "not-a-culture-xx" });

        // Assert
        Assert.StartsWith("Nothing was summarized", result, StringComparison.Ordinal);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task WithoutViewResponses_NothingIsSummarized()
    {
        // Arrange
        _canRead = false;

        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback", ["question"] = "q1" });

        // Assert
        Assert.StartsWith("Nothing was summarized", result, StringComparison.Ordinal);
        Assert.Contains("isn't allowed", result, StringComparison.Ordinal);
        Assert.Empty(_inputs);
    }

    [Fact]
    public async Task ForSomeoneNotSignedIn_TheToolRefuses()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "feedback", ["question"] = "q1" }, signedIn: false);

        // Assert
        Assert.Contains("signed-in", result, StringComparison.Ordinal);
        Assert.Empty(_inputs);
    }

    private async Task<string> InvokeAsync(Dictionary<string, object> values, bool signedIn = true)
    {
        var user = signedIn ? TestSecurity.User("kim") : new ClaimsPrincipal(new ClaimsIdentity());
        var definition = new SurveyDefinition
        {
            Pages =
            [
                new SurveyPage
                {
                    Id = "p1",
                    Questions =
                    [
                        new SurveyQuestion { Id = "q1", Name = "q_change", ControlType = "LongText", Title = "What should change?" },
                        new SurveyQuestion { Id = "q2", Name = "q_rating", ControlType = "SingleChoice", Title = "How was it?" },
                    ],
                },
            ],
        };

        var surveys = new Mock<ISurveyManager>();
        surveys.Setup(manager => manager.FindByIdAsync("survey1", It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        surveys.Setup(manager => manager.FindByNameAsync("feedback", It.IsAny<CancellationToken>())).ReturnsAsync(_survey);

        var versions = new Mock<ISurveyVersionCache>();
        versions.Setup(cache => cache.GetPublishedAsync(_survey, It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyVersion { Number = 1, Definition = definition });

        var authorization = new Mock<ISurveyAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), _survey, SurveyOperation.ViewResponses, It.IsAny<CancellationToken>())).ReturnsAsync(() => _canRead);

        var aggregates = new Mock<ISurveyAnswerAggregates>();
        aggregates.Setup(service => service.TextSamplesAsync(It.IsAny<SurveyAnswerFilter>(), "q1", It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _answers);

        var registry = new Mock<ISurveyControlRegistry>();
        registry.Setup(service => service.GetControl("LongText")).Returns(new SurveyControlDescriptor { Name = "LongText", Category = SurveyControlCategories.Text, Capabilities = SurveyControlCapabilities.Answerable });
        registry.Setup(service => service.GetControl("SingleChoice")).Returns(new SurveyControlDescriptor { Name = "SingleChoice", Category = SurveyControlCategories.Choice, Capabilities = SurveyControlCapabilities.Answerable | SurveyControlCapabilities.UsesChoices });

        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(surveys.Object)
            .AddSingleton(authorization.Object)
            .AddSingleton(new SurveyAnswerSummarizer(_completer.Object, surveys.Object, versions.Object, authorization.Object, aggregates.Object, registry.Object, null))
            .BuildServiceProvider();

        var arguments = new AIFunctionArguments(values) { Services = services };

        return Assert.IsType<string>(await new SummarizeSurveyAnswersTool().InvokeAsync(arguments, TestContext.Current.CancellationToken));
    }
}
