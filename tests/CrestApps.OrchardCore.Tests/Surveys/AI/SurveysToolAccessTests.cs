using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Surveys.AI;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// Who may call the tools that name a survey: <c>get_survey_results</c> whoever may view its responses, and
/// <c>add_survey_pages</c> whoever may change it, with the permission for every survey, the one for their own, or the
/// access another module grants.
/// </summary>
public sealed class SurveysToolAccessTests
{
    private readonly Survey _ownSurvey = new() { ItemId = "s-own", Name = "lunch", OwnerId = AgentToolTestContext.UserId };
    private readonly Survey _othersSurvey = new() { ItemId = "s-others", Name = "parking", OwnerId = "somebody-else" };

    [Theory]
    [InlineData("parking", "ViewSurveyResponses", true)]
    [InlineData(" s-others ", "ViewSurveyResponses", true)]
    [InlineData("parking", "ViewOwnSurveyResponses", false)]
    [InlineData("lunch", "ViewOwnSurveyResponses", true)]
    [InlineData("s-own", "ViewOwnSurveyResponses", true)]
    [InlineData("lunch", "ManageSurveyTemplates", false)]
    public async Task TheRule_NeedsToViewTheResponsesOfTheSurvey(string survey, string held, bool expected)
    {
        // Act
        var decision = await DecideAsync(survey, held);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("parking", "ManageSurveys", true)]
    [InlineData("parking", "ManageOwnSurveys", false)]
    [InlineData("lunch", "ManageOwnSurveys", true)]
    [InlineData("lunch", "ViewSurveyResponses", false)]
    [InlineData("missing", "ManageSurveys", false)]
    public async Task AddingPages_NeedsToChangeTheSurvey(string survey, string held, bool expected)
    {
        // Act
        var decision = await DecideAsync(survey, held, SurveysAIConstants.Tools.AddSurveyPages);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task AccessThatAnotherModuleGrants_IsEnough()
    {
        // Arrange: such as the staff of the course the quiz belongs to.
        var provider = new Mock<ISurveyAccessProvider>();
        provider.Setup(value => value.GrantsAsync(It.IsAny<ClaimsPrincipal>(), _othersSurvey, SurveyOperation.ViewResponses, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var decision = await DecideAsync("parking", "nothing", accessProviders: provider.Object);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public async Task TheRefusal_IsTheSame_ForASurveyThatDoesNotExistAndOneTheCallerMayNotRead()
    {
        // Act
        var notAllowed = await DecideAsync("parking", "ViewOwnSurveyResponses");
        var missing = await DecideAsync("nothing", "ViewSurveyResponses");

        // Assert
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace("parking", "nothing", StringComparison.Ordinal), missing.Reason);
    }

    private async Task<AIToolAccessDecision> DecideAsync(string survey, string held, string tool = SurveysAIConstants.Tools.GetSurveyResults, params ISurveyAccessProvider[] accessProviders)
    {
        var surveys = new Mock<ISurveyManager>();
        surveys.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(Find(candidate => candidate.ItemId == id)));
        surveys.Setup(manager => manager.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken _) => ValueTask.FromResult(Find(candidate => candidate.Name == name)));

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => permission.Name == held);

        foreach (var accessProvider in accessProviders)
        {
            services.AddSingleton(accessProvider);
        }

        services.AddSingleton<ISurveyAuthorizationService, SurveyAuthorizationService>();
        services.AddSingleton(new SurveyResultsReader(surveys.Object, Mock.Of<ISurveyVersionCache>(), Mock.Of<ISurveyAnswerAggregates>(), Mock.Of<ISurveyControlRegistry>(), siteService: null));

        await using var provider = services.BuildServiceProvider();

        return await AIToolAccessTestServices.DecideAsync(tool, provider, new() { ["survey"] = survey });
    }

    private Survey Find(Func<Survey, bool> predicate)
        => new[] { _ownSurvey, _othersSurvey }.FirstOrDefault(predicate);
}
