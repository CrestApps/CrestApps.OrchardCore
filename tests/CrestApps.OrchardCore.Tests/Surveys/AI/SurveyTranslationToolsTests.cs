using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// getSurveyTranslations and saveSurveyTranslations work as the survey's Translations page does, through its editor:
/// Manage on the survey, the site's cultures but the default one, HTML texts sanitized, unknown keys left out, and a
/// draft changed since its texts were read never replaced.
/// </summary>
public sealed class SurveyTranslationToolsTests
{
    private static readonly DateTime _stamp = new(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);

    private readonly Survey _survey;
    private readonly Mock<ISurveyManager> _manager = new();
    private readonly List<(SurveyDefinition Draft, DateTime? Expected)> _saves = [];
    private bool _canManage = true;

    public SurveyTranslationToolsTests()
    {
        _survey = new Survey
        {
            ItemId = "survey1",
            Name = "feedback",
            Title = "Feedback",
            DraftModifiedUtc = _stamp,
            Draft = new SurveyDefinition
            {
                Title = "Feedback",
                Pages =
                [
                    new SurveyPage
                    {
                        Id = "p1",
                        Name = "page_1",
                        Title = "Your visit",
                        Questions = [new SurveyQuestion { Id = "q1", Name = "q_age", ControlType = "Number", Title = "How old are you?", Description = "<p>Your age</p>" }],
                    },
                ],
            },
        };

        _manager.Setup(manager => manager.FindByIdAsync("survey1", It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _manager.Setup(manager => manager.FindByNameAsync("feedback", It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _manager.Setup(manager => manager.SaveDraftAsync(_survey, It.IsAny<SurveyDefinition>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Survey survey, SurveyDefinition draft, DateTime? expected, CancellationToken _) =>
            {
                if (expected is { } value && survey.DraftModifiedUtc is { } actual && value != actual)
                {
                    return SurveyErrorCode.Busy;
                }

                _saves.Add((draft, expected));
                survey.Draft = draft;
                survey.DraftModifiedUtc = (survey.DraftModifiedUtc ?? _stamp).AddSeconds(1);

                return SurveyErrorCode.None;
            });
    }

    [Fact]
    public async Task Get_ListsTheTextsOfACulture_WithWhatIsMissing_AndTheDraftStamp()
    {
        // Act
        var result = await InvokeAsync(new GetSurveyTranslationsTool(), new() { ["survey"] = "feedback", ["culture"] = "FR-fr" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var root = document.RootElement;
        Assert.Equal("fr-FR", root.GetProperty("culture").GetString());
        Assert.Equal(_stamp.Ticks.ToString(CultureInfo.InvariantCulture), root.GetProperty("draftStamp").GetString());
        var question = root.GetProperty("entries").EnumerateArray().Single(entry => entry.GetProperty("key").GetString() == "title:q1");
        Assert.Equal("How old are you?", question.GetProperty("original").GetString());
        Assert.Equal("missing", question.GetProperty("state").GetString());
        Assert.Equal(root.GetProperty("texts").GetInt32(), root.GetProperty("missing").GetInt32());
    }

    [Fact]
    public async Task Get_WithoutACulture_ListsTheSitesCulturesButTheDefault()
    {
        // Act
        var result = await InvokeAsync(new GetSurveyTranslationsTool(), new() { ["survey"] = "feedback" });

        // Assert
        Assert.StartsWith("Nothing was read", result, StringComparison.Ordinal);
        Assert.Contains("fr-FR", result, StringComparison.Ordinal);
        Assert.DoesNotContain("en-US", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_WritesTheTranslations_SanitizesHtml_AndListsUnknownKeys()
    {
        // Act
        var result = await InvokeAsync(new SaveSurveyTranslationsTool(), new()
        {
            ["survey"] = "feedback",
            ["culture"] = "fr-FR",
            ["draftStamp"] = _stamp.Ticks.ToString(CultureInfo.InvariantCulture),
            ["translations"] = JsonElement.Parse("""{ "title:q1": "Quel âge avez-vous ?", "description:q1": "<p>Votre âge</p><script>alert(1)</script>", "title:nope": "Rien", "survey:title": "" }"""),
        });

        // Assert
        var (draft, expected) = Assert.Single(_saves);
        Assert.Equal(_stamp, expected);
        var french = SurveyTranslations.Texts(draft, "fr-FR");
        Assert.Equal("Quel âge avez-vous ?", french["title:q1"]);
        Assert.DoesNotContain("<script>", french.Values.Single(text => text.Contains("Votre", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.False(french.ContainsKey("survey:title"));
        using var document = JsonDocument.Parse(result);
        Assert.Equal("title:nope", Assert.Single(document.RootElement.GetProperty("unknownKeys").EnumerateArray()).GetString());
        Assert.Equal("survey:title", Assert.Single(document.RootElement.GetProperty("emptyLeftOut").EnumerateArray()).GetString());
        Assert.NotEqual(_stamp.Ticks.ToString(CultureInfo.InvariantCulture), document.RootElement.GetProperty("draftStamp").GetString());
    }

    [Fact]
    public async Task Save_WithAnOldDraftStamp_ReplacesNothing()
    {
        // Act
        var result = await InvokeAsync(new SaveSurveyTranslationsTool(), new()
        {
            ["survey"] = "feedback",
            ["culture"] = "fr-FR",
            ["draftStamp"] = _stamp.AddMinutes(-5).Ticks.ToString(CultureInfo.InvariantCulture),
            ["translations"] = JsonElement.Parse("""{ "title:q1": "Quel âge avez-vous ?" }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains("someone changed", result, StringComparison.Ordinal);
        Assert.Empty(_saves);
    }

    [Fact]
    public async Task Save_WithoutADraftStamp_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new SaveSurveyTranslationsTool(), new()
        {
            ["survey"] = "feedback",
            ["culture"] = "fr-FR",
            ["translations"] = JsonElement.Parse("""{ "title:q1": "Quel âge avez-vous ?" }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Empty(_saves);
    }

    [Fact]
    public async Task Save_ToTheDefaultCulture_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new SaveSurveyTranslationsTool(), new()
        {
            ["survey"] = "feedback",
            ["culture"] = "en-US",
            ["draftStamp"] = _stamp.Ticks.ToString(CultureInfo.InvariantCulture),
            ["translations"] = JsonElement.Parse("""{ "title:q1": "How old?" }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Empty(_saves);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithoutManage_NothingIsReadOrSaved(bool save)
    {
        // Arrange
        _canManage = false;

        // Act
        var result = save
            ? await InvokeAsync(new SaveSurveyTranslationsTool(), new()
            {
                ["survey"] = "feedback",
                ["culture"] = "fr-FR",
                ["draftStamp"] = _stamp.Ticks.ToString(CultureInfo.InvariantCulture),
                ["translations"] = JsonElement.Parse("""{ "title:q1": "Quel âge avez-vous ?" }"""),
            })
            : await InvokeAsync(new GetSurveyTranslationsTool(), new() { ["survey"] = "feedback", ["culture"] = "fr-FR" });

        // Assert
        Assert.StartsWith(save ? "Nothing was saved" : "Nothing was read", result, StringComparison.Ordinal);
        Assert.DoesNotContain("How old", result, StringComparison.Ordinal);
        Assert.Empty(_saves);
    }

    [Fact]
    public async Task ForSomeoneNotSignedIn_TheToolsRefuse()
    {
        // Act
        var result = await InvokeAsync(new GetSurveyTranslationsTool(), new() { ["survey"] = "feedback", ["culture"] = "fr-FR" }, signedIn: false);

        // Assert
        Assert.Contains("signed-in", result, StringComparison.Ordinal);
    }

    private async Task<string> InvokeAsync(AIFunction tool, Dictionary<string, object> values, bool signedIn = true)
    {
        var user = signedIn ? TestSecurity.User("kim") : new ClaimsPrincipal(new ClaimsIdentity());
        var authorization = new Mock<ISurveyAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), _survey, SurveyOperation.Manage, It.IsAny<CancellationToken>())).ReturnsAsync(() => _canManage);

        var localization = new Mock<ILocalizationService>();
        localization.Setup(service => service.GetSupportedCulturesAsync()).ReturnsAsync(["en-US", "fr-FR"]);
        localization.Setup(service => service.GetDefaultCultureAsync()).ReturnsAsync("en-US");

        var sanitizer = new Mock<IHtmlSanitizerService>();
        sanitizer.Setup(service => service.Sanitize(It.IsAny<string>())).Returns((string html) => html.Replace("<script>alert(1)</script>", string.Empty, StringComparison.Ordinal));

        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(_manager.Object)
            .AddSingleton(authorization.Object)
            .AddSingleton(new SurveyTranslationEditor(_manager.Object, localization.Object, sanitizer.Object))
            .BuildServiceProvider();

        var arguments = new AIFunctionArguments(values) { Services = services };

        return Assert.IsType<string>(await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken));
    }
}
