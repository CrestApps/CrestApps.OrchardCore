using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Controllers;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.AI.ViewModels;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Surveys.Translations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

public sealed class SurveysAIControllerTranslateTests
{
    [Fact]
    public async Task Translate_OfASurveyDeletedWhileTheModelRan_SaysTheSurveyIsGone()
    {
        // Arrange: the survey exists when the translation starts and is deleted while the model translates it.
        var survey = new Survey { ItemId = "s1", Name = "customer", Draft = TranslationsDefinitions.Create(), DraftModifiedUtc = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc) };
        var deleted = false;

        var surveys = new Mock<ISurveyManager>();
        surveys.Setup(manager => manager.FindByIdAsync("s1", It.IsAny<CancellationToken>())).ReturnsAsync(() => deleted ? null : survey);

        var authorization = new Mock<ISurveyAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Survey>(), SurveyOperation.Manage, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var completer = new Mock<ISurveysAICompleter>();
        completer.Setup(service => service.IsAvailableAsync()).ReturnsAsync(true);
        completer.Setup(service => service.CompleteAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, IDictionary<string, object> _, string input, CancellationToken _) =>
            {
                deleted = true;
                var output = new JsonObject();

                foreach (var (key, value) in JsonNode.Parse(input).AsObject())
                {
                    output[key] = "FR " + value.GetValue<string>();
                }

                return output.ToJsonString();
            });

        var sanitizer = new Mock<IHtmlSanitizerService>();
        sanitizer.Setup(service => service.Sanitize(It.IsAny<string>())).Returns<string>(html => html);

        var localization = new Mock<ILocalizationService>();
        localization.Setup(service => service.GetSupportedCulturesAsync()).ReturnsAsync(["en-US", "fr"]);
        localization.Setup(service => service.GetDefaultCultureAsync()).ReturnsAsync("en-US");

        var notifier = new RecordingNotifier();
        var translator = new SurveyTranslationAssistant(completer.Object, surveys.Object, authorization.Object, sanitizer.Object);
        var controller = new SurveysAIController(surveys.Object, authorization.Object, null, null, translator, completer.Object, localization.Object, notifier, new EchoHtmlLocalizer<SurveysAIController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("Test")) } },
        };

        // Act
        var result = await controller.TranslatePost("s1", new SurveyAITranslateViewModel { Culture = "fr" });

        // Assert: the page says the survey no longer exists, not that the AI model may be missing.
        var entry = Assert.Single(notifier.Entries);
        Assert.Equal(NotifyType.Error, entry.Type);
        Assert.Equal("This survey was deleted while it was being translated, so nothing was saved.", Assert.IsType<Microsoft.AspNetCore.Mvc.Localization.LocalizedHtmlString>(entry.Message).Name);
        var redirect = Assert.IsType<RedirectToRouteResult>(result);
        Assert.Equal("SurveysIndex", redirect.RouteName);
    }
}
