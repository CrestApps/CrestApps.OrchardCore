using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.IntegrationTests;

/// <summary>
/// A preview with Show Hidden Questions shows the questions the rules hide, and tells the runner script to leave them
/// shown.
/// </summary>
public sealed partial class SurveyRespondingTests
{
    [Fact]
    public async Task Preview_WithShowHiddenQuestions_ShowsTheRuleHiddenQuestion_AndTellsTheRunnerToKeepItShown()
    {
        // Arrange: the second question shows only when the first is answered "yes", so it starts hidden.
        var (surveyId, _, _) = await PublishAsync("Preview hidden check", definition => definition.Pages[0].Questions.Add(new SurveyQuestion
        {
            Id = "q2",
            Name = "follow_up",
            ControlType = SurveyControlNames.ShortText,
            Title = "Why?",
            Visibility = new SurveyVisibility
            {
                Mode = VisibilityMode.ShowWhen,
                Rule = new ConditionRule { Conditions = [new Condition { Source = "q1", Operator = ConditionOperator.Is, Values = ["yes"] }] },
            },
        }));
        using var admin = await _fixture.CreateClientAsync("admin");
        var cancellationToken = TestContext.Current.CancellationToken;
        var previewPage = await admin.GetStringAsync($"Admin/surveys/{surveyId}/preview", cancellationToken);
        var preview = await admin.PostAsync($"Admin/surveys/{surveyId}/preview", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SurveysSiteFixture.Token(previewPage),
            ["version"] = "published",
        }), cancellationToken);
        var responsePath = preview.Headers.Location?.OriginalString;
        Assert.False(string.IsNullOrEmpty(responsePath));
        var responseId = ResponseIdPattern().Match(responsePath).Groups["id"].Value;

        // Act
        var hidden = await admin.GetStringAsync($"s/r/{responseId}?preview=true&hidden=false", cancellationToken);
        var shown = await admin.GetStringAsync($"s/r/{responseId}?preview=true&hidden=true", cancellationToken);

        // Assert
        Assert.DoesNotContain("data-show-hidden=\"true\"", hidden, StringComparison.Ordinal);
        Assert.Matches(HiddenAttributePattern(), FollowUpTag(hidden));
        Assert.Contains("data-show-hidden=\"true\"", shown, StringComparison.Ordinal);
        Assert.DoesNotMatch(HiddenAttributePattern(), FollowUpTag(shown));
    }

    // The opening tag of the follow-up question's wrapper.
    private static string FollowUpTag(string html)
    {
        var title = html.IndexOf("Why?", StringComparison.Ordinal);
        Assert.True(title >= 0, "The page has no follow-up question.");
        var start = html.LastIndexOf("<div class=", html.LastIndexOf("data-control-type=\"ShortText\"", title, StringComparison.Ordinal), StringComparison.Ordinal);

        return html[start..(html.IndexOf('>', start) + 1)];
    }

    [GeneratedRegex("\\shidden(=|\\s|>)")]
    private static partial Regex HiddenAttributePattern();

    [GeneratedRegex("s/r/(?<id>[^/?]+)")]
    private static partial Regex ResponseIdPattern();
}
