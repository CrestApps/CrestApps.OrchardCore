using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.Api;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.Extras;

public sealed class SurveysApiEndpointsTests
{
    [Fact]
    public async Task ListSurveys_WithoutManagePermission_IsForbidden()
    {
        // Arrange
        var http = Context();

        // Act
        var result = await SurveysApiEndpoints.ListSurveysAsync(null, null, http, Deny(), null, null);

        // Assert
        Assert.IsType<ForbidHttpResult>(result);
    }

    [Fact]
    public async Task Definition_WithoutRespondPermission_IsForbidden()
    {
        // Arrange
        var http = Context();

        // Act
        var result = await SurveysApiEndpoints.GetDefinitionAsync("s1", null, null, http, Deny(), null, null, null, null, null, null, null, null, null);

        // Assert
        Assert.IsType<ForbidHttpResult>(result);
    }

    [Fact]
    public async Task Start_WithoutRespondPermission_IsForbidden()
    {
        // Arrange
        var http = Context();

        // Act
        var result = await SurveysApiEndpoints.StartAsync(new StartResponseInput { SurveyId = "s1" }, http, Deny(), null, null, null, null);

        // Assert
        Assert.IsType<ForbidHttpResult>(result);
    }

    [Fact]
    public async Task Complete_WithoutRespondPermission_IsForbidden()
    {
        // Arrange
        var http = Context();

        // Act
        var result = await SurveysApiEndpoints.CompleteAsync("r1", new SubmitPageInput(), http, Deny(), null);

        // Assert
        Assert.IsType<ForbidHttpResult>(result);
    }

    [Fact]
    public async Task Complete_OnAPageBeforeTheLast_Answers409_AndStaysOnThePage()
    {
        // Arrange: a two-page survey on its first page.
        await using var harness = await RuntimeTestHarness.CreateAsync();
        var survey = await harness.PublishAsync(RuntimeSurveys.Definition(
            RuntimeSurveys.Page("p1", RuntimeSurveys.Text("q1")),
            RuntimeSurveys.Page("p2", RuntimeSurveys.Text("q2"))));
        var response = (await harness.StartAsync(survey, "u1")).Response;

        // Act: "complete" answers the last page, but the respondent is still on page 1.
        var early = await PostAsync(harness, (services, http) => SurveysApiEndpoints.CompleteAsync(response.ItemId, Answer("q1"), http, Allow(), services.GetRequiredService<ISurveyResponseService>()));
        var afterEarly = await harness.FindAsync(response.ItemId);

        await PostAsync(harness, (services, http) => SurveysApiEndpoints.SubmitPageAsync(response.ItemId, "p1", Answer("q1"), http, Allow(), services.GetRequiredService<ISurveyResponseService>()));
        var onLast = await PostAsync(harness, (services, http) => SurveysApiEndpoints.CompleteAsync(response.ItemId, Answer("q2"), http, Allow(), services.GetRequiredService<ISurveyResponseService>()));
        var completed = await harness.FindAsync(response.ItemId);

        // Assert
        var problem = Assert.IsType<ProblemHttpResult>(early);
        Assert.Equal(StatusCodes.Status409Conflict, problem.StatusCode);
        Assert.Equal("p1", afterEarly.CurrentPageId);
        Assert.Equal(SurveyResponseStatus.InProgress, afterEarly.Status);
        Assert.IsNotType<ProblemHttpResult>(onLast);
        Assert.Equal(SurveyResponseStatus.Completed, completed.Status);
    }

    [Fact]
    public async Task EveryCall_SendsNoStore()
    {
        // Arrange: the respondent GETs return answers, so no browser or shared proxy may keep them.
        var http = Context();
        var invocation = new DefaultEndpointFilterInvocationContext(http);

        // Act
        var result = await SurveysApiEndpoints.NoStoreAndUnreadableSecretFilterAsync(invocation, _ => ValueTask.FromResult<object>(TypedResults.Ok()));

        // Assert
        Assert.IsType<Ok>(result);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task UnreadableAnonymitySecret_Answers503ProblemInsteadOfAnUnhandledError()
    {
        // Arrange: minimal APIs skip MVC exception filters, so the group's endpoint filter turns the failure into a result.
        var http = Context();
        var invocation = new DefaultEndpointFilterInvocationContext(http);

        // Act
        var result = await SurveysApiEndpoints.NoStoreAndUnreadableSecretFilterAsync(invocation, _ => throw new SurveyAnonymitySecretUnreadableException("unreadable"));

        // Assert
        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
    }

    private static DefaultHttpContext Context()
        => new() { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Api")) };

    private static SubmitPageInput Answer(string questionId)
        => new() { Answers = new JsonObject { [questionId] = "a" } };

    private static Task<IResult> PostAsync(RuntimeTestHarness harness, Func<IServiceProvider, HttpContext, Task<IResult>> call)
        => harness.RunAsync(services =>
        {
            var http = Context();

            http.RequestServices = services;

            return call(services, http);
        });

    private static IAuthorizationService Allow()
    {
        var service = new Mock<IAuthorizationService>();

        service.Setup(authorization => authorization.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return service.Object;
    }

    private static IAuthorizationService Deny()
    {
        var service = new Mock<IAuthorizationService>();

        service.Setup(authorization => authorization.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Failed());

        return service.Object;
    }
}
