using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// createSurveyDraft takes a template of the new survey page as the Create page does: Manage own surveys, the template's
/// kind, a checked technical name, and no AI model call; an unknown template lists the templates.
/// </summary>
public sealed class CreateSurveyDraftToolTests
{
    private readonly Mock<ISurveyManager> _manager = new();
    private readonly List<SurveyCreateRequest> _created = [];

    public CreateSurveyDraftToolTests()
    {
        _manager.Setup(manager => manager.CreateSurveyAsync(It.IsAny<SurveyCreateRequest>(), It.IsAny<CancellationToken>()))
            .Callback<SurveyCreateRequest, CancellationToken>((request, _) => _created.Add(request))
            .ReturnsAsync((SurveyCreateRequest request, CancellationToken _) => new Survey
            {
                ItemId = "new1",
                Name = request.Name ?? "event-feedback",
                Title = request.Title,
                Kind = request.Kind,
                Status = SurveyStatus.Draft,
            });
        _manager.Setup(manager => manager.FindByNameAsync("taken", It.IsAny<CancellationToken>())).ReturnsAsync(new Survey { ItemId = "other", Name = "taken" });
    }

    [Fact]
    public async Task FromATemplate_CreatesADraftOfTheTemplatesKind_WithoutTheModel()
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "quiz-basics", ["title"] = "Week 1 quiz", ["kind"] = "Poll" });

        // Assert
        var request = Assert.Single(_created);
        Assert.Equal("quiz-basics", request.Template);
        Assert.Equal("Quiz", request.Kind);
        Assert.Equal("Week 1 quiz", request.Title);
        Assert.Null(request.Definition);
        using var document = JsonDocument.Parse(result);
        Assert.Equal("Draft", document.RootElement.GetProperty("status").GetString());
        Assert.Equal("~/Admin/surveys/new1/design", document.RootElement.GetProperty("designer").GetString());
    }

    [Fact]
    public async Task FromATemplate_TakesAValidFreeTechnicalName()
    {
        // Act
        await InvokeAsync(new() { ["template"] = "blank", ["title"] = "Feedback", ["name"] = "event-feedback" });

        // Assert
        Assert.Equal("event-feedback", Assert.Single(_created).Name);
    }

    [Fact]
    public async Task AnUnknownTemplate_ListsTheTemplates_AndCreatesNothing()
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "nps", ["title"] = "Feedback" });

        // Assert
        Assert.StartsWith("Nothing was created", result, StringComparison.Ordinal);
        Assert.Contains("blank (Blank survey, Survey)", result, StringComparison.Ordinal);
        Assert.Contains("quiz-basics", result, StringComparison.Ordinal);
        Assert.Empty(_created);
    }

    [Theory]
    [InlineData("Event Feedback")]
    [InlineData("taken")]
    public async Task AnInvalidOrTakenName_IsRefused(string name)
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "blank", ["title"] = "Feedback", ["name"] = name });

        // Assert
        Assert.StartsWith("Nothing was created", result, StringComparison.Ordinal);
        Assert.Empty(_created);
    }

    [Fact]
    public async Task ATemplateWithoutATitle_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "blank" });

        // Assert
        Assert.Contains("needs a title", result, StringComparison.Ordinal);
        Assert.Empty(_created);
    }

    [Fact]
    public async Task BothATemplateAndInstructions_AreRefused()
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "blank", ["title"] = "Feedback", ["instructions"] = "Ask about the event." });

        // Assert
        Assert.Contains("not both", result, StringComparison.Ordinal);
        Assert.Empty(_created);
    }

    [Fact]
    public async Task NeitherATemplateNorInstructions_ListsTheTemplates()
    {
        // Act
        var result = await InvokeAsync(new() { ["title"] = "Feedback" });

        // Assert
        Assert.StartsWith("Nothing was created", result, StringComparison.Ordinal);
        Assert.Contains("quiz-basics", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutManageOwnSurveys_NothingIsCreatedOrListed()
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "nps", ["title"] = "Feedback" }, TestSecurity.Granting());

        // Assert
        Assert.StartsWith("Nothing was created", result, StringComparison.Ordinal);
        Assert.DoesNotContain("quiz-basics", result, StringComparison.Ordinal);
        Assert.Empty(_created);
    }

    [Fact]
    public async Task ForSomeoneNotSignedIn_TheToolRefuses()
    {
        // Act
        var result = await InvokeAsync(new() { ["template"] = "blank", ["title"] = "Feedback" }, signedIn: false);

        // Assert
        Assert.Contains("signed-in", result, StringComparison.Ordinal);
        Assert.Empty(_created);
    }

    private async Task<string> InvokeAsync(Dictionary<string, object> values, IAuthorizationService authorization = null, bool signedIn = true)
    {
        var user = signedIn ? TestSecurity.User("kim") : new ClaimsPrincipal(new ClaimsIdentity());
        var provider = new Mock<ISurveyTemplateProvider>();
        provider.Setup(item => item.GetTemplatesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyTemplateDescriptor { Name = "quiz-basics", Title = "Quiz basics", Kind = SurveyKinds.Quiz, Position = 5 },
            new SurveyTemplateDescriptor { Name = "blank", Title = "Blank survey", Kind = SurveyKinds.Survey, Position = 0 },
        ]);

        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(authorization ?? TestSecurity.Granting(SurveysPermissions.ManageOwnSurveys))
            .AddSingleton(new SurveyTemplateCatalog([provider.Object], _manager.Object))
            .BuildServiceProvider();

        var arguments = new AIFunctionArguments(values) { Services = services };

        return Assert.IsType<string>(await new CreateSurveyDraftTool().InvokeAsync(arguments, TestContext.Current.CancellationToken));
    }
}
