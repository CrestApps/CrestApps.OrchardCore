using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Tests.Surveys.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.Results;

/// <summary>
/// The responses list moved from SurveyResponsesController.Index into SurveyResponseList: the page, the API and the AI
/// tools list through it, so these tests guard the small-group rule, the label search and the order of the page.
/// </summary>
public sealed class SurveyResponseListTests : IAsyncLifetime
{
    private SurveyResponsesToolHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await SurveyResponsesToolHarness.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task ListAsync_OfAnIdentifiedSurvey_ListsNewestFirst_AndFiltersByStatus()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(
            SurveyResponsesToolHarness.Response("a", "quiz", minutes: 1),
            SurveyResponsesToolHarness.Response("b", "quiz", minutes: 3),
            SurveyResponsesToolHarness.Response("c", "quiz", SurveyResponseStatus.Abandoned, minutes: 2));
        await using var session = _harness.Store.OpenSession();
        var list = _harness.Services(session).GetRequiredService<SurveyResponseList>();
        var survey = await new SurveyStore(session).FindByIdAsync("quiz", TestContext.Current.CancellationToken);

        // Act
        var all = await list.ListAsync(survey, null, 0, 10, TestContext.Current.CancellationToken);
        var completed = await list.ListAsync(survey, new SurveyResponseListFilter { Status = nameof(SurveyResponseStatus.Completed) }, 0, 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["b", "c", "a"], all.Items.Select(item => item.ItemId));
        Assert.Equal(3, all.Count);
        Assert.Equal(["b", "a"], completed.Items.Select(item => item.ItemId));
        Assert.False(all.IsAnonymous);
    }

    [Fact]
    public async Task ListAsync_OfAnAnonymousSurveyBelowItsMinimum_ListsNothing()
    {
        // Arrange: four completed responses under a minimum group size of five.
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        await _harness.SaveResponsesAsync(Enumerable.Range(0, 4).Select(index => SurveyResponsesToolHarness.Response($"r{index}", "anon", minutes: index)).ToArray());
        await using var session = _harness.Store.OpenSession();
        var survey = await new SurveyStore(session).FindByIdAsync("anon", TestContext.Current.CancellationToken);

        // Act
        var page = await _harness.Services(session).GetRequiredService<SurveyResponseList>().ListAsync(survey, null, 0, 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(page.Items);
        Assert.Equal(5, page.HiddenBelow);
    }

    [Fact]
    public async Task ListAsync_OfAnAnonymousSurvey_LeavesOutALoneStatus_AndOrdersByRandomIds()
    {
        // Arrange: five completed responses and one lone abandoned one.
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        await _harness.SaveResponsesAsync(
            SurveyResponsesToolHarness.Response("e", "anon", minutes: 1),
            SurveyResponsesToolHarness.Response("b", "anon", minutes: 2),
            SurveyResponsesToolHarness.Response("d", "anon", minutes: 3),
            SurveyResponsesToolHarness.Response("a", "anon", minutes: 4),
            SurveyResponsesToolHarness.Response("c", "anon", minutes: 5),
            SurveyResponsesToolHarness.Response("lone", "anon", SurveyResponseStatus.Abandoned, minutes: 6));
        await using var session = _harness.Store.OpenSession();
        var survey = await new SurveyStore(session).FindByIdAsync("anon", TestContext.Current.CancellationToken);

        // Act
        var page = await _harness.Services(session).GetRequiredService<SurveyResponseList>().ListAsync(survey, null, 0, 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["a", "b", "c", "d", "e"], page.Items.Select(item => item.ItemId));
        Assert.True(page.HidesSmallStatusGroups);
        Assert.True(page.IsAnonymous);
    }

    [Fact]
    public async Task ListAsync_OfAnAnonymousSurvey_NeverMatchesAResponseNumber()
    {
        // Arrange
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        await _harness.SaveResponsesAsync(Enumerable.Range(0, 5).Select(index => SurveyResponsesToolHarness.Response(((char)('a' + index)).ToString(), "anon", minutes: index)).ToArray());
        await using var session = _harness.Store.OpenSession();
        var survey = await new SurveyStore(session).FindByIdAsync("anon", TestContext.Current.CancellationToken);
        var list = _harness.Services(session).GetRequiredService<SurveyResponseList>();

        // Act: R-a is the number of response a.
        var all = await list.ListAsync(survey, null, 0, 10, TestContext.Current.CancellationToken);
        var page = await list.ListAsync(survey, new SurveyResponseListFilter { Search = "R-a" }, 0, 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(5, all.Items.Count);
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task MayRemoveAsync_RefusesTheUsersOwnResponse_AndAGivenGradeWithoutTheScoreChangeRight()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        var own = SurveyResponsesToolHarness.Response("own", "quiz", userId: "grader");
        var graded = SurveyResponsesToolHarness.Response("graded", "quiz");
        var inProgress = SurveyResponsesToolHarness.Response("open", "quiz", SurveyResponseStatus.InProgress);
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var list = services.GetRequiredService<SurveyResponseList>();
        var user = services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext.User;
        var survey = new Survey { ItemId = "quiz" };
        _harness.AllowsScoreChanges = false;

        // Act and assert
        Assert.False(await list.MayRemoveAsync(user, survey, own, TestContext.Current.CancellationToken));
        Assert.False(await list.MayRemoveAsync(user, survey, graded, TestContext.Current.CancellationToken));
        Assert.True(await list.MayRemoveAsync(user, survey, inProgress, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RemoveAsync_VoidsOnlyTheResponsesOfTheSurveyTheUserMayRemove()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveSurveyAsync("other", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(
            SurveyResponsesToolHarness.Response("mine", "quiz", userId: "grader"),
            SurveyResponsesToolHarness.Response("theirs", "quiz", SurveyResponseStatus.Abandoned),
            SurveyResponsesToolHarness.Response("elsewhere", "other", SurveyResponseStatus.Abandoned));
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var user = services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext.User;
        var survey = await new SurveyStore(session).FindByIdAsync("quiz", TestContext.Current.CancellationToken);

        // Act
        var result = await services.GetRequiredService<SurveyResponseList>().RemoveAsync(user, survey, ["mine", "theirs", "elsewhere"], SurveyResponseRemovalKind.Void, "Spam", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["theirs"], result.Done);
        Assert.Equal(["mine"], result.Refused);
        Assert.Equal(["elsewhere"], result.NotFound);
        _harness.Responses.Verify(service => service.VoidAsync("theirs", "grader", "Spam", It.IsAny<CancellationToken>()), Times.Once);
        _harness.Responses.Verify(service => service.VoidAsync("mine", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GradingRules_RefuseTheUsersOwnResponse_AndAResponseOfAnAnonymousSurveyBelowItsMinimum()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveSurveyAsync("anon", SurveyResponsesToolHarness.Quiz(), anonymous: true, minimum: 5);
        var hidden = SurveyResponsesToolHarness.Response("hidden", "anon");
        await _harness.SaveResponsesAsync(hidden);
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var rules = services.GetRequiredService<SurveyGradingRules>();
        var user = services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext.User;
        var surveys = new SurveyStore(session);

        // Act
        var own = await rules.RefuseAsync(user, await surveys.FindByIdAsync("quiz", TestContext.Current.CancellationToken), SurveyResponsesToolHarness.Response("own", "quiz", userId: "grader"), TestContext.Current.CancellationToken);
        var small = await rules.RefuseAsync(user, await surveys.FindByIdAsync("anon", TestContext.Current.CancellationToken), hidden, TestContext.Current.CancellationToken);
        var open = await rules.RefuseAsync(user, await surveys.FindByIdAsync("quiz", TestContext.Current.CancellationToken), SurveyResponsesToolHarness.Response("theirs", "quiz"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(SurveyGradingRefusal.OwnResponse, own);
        Assert.Equal(SurveyGradingRefusal.HiddenGroup, small);
        Assert.Equal(SurveyGradingRefusal.None, open);
    }

    [Fact]
    public async Task GradingRules_HasOwnResponse_FindsTheGradersResponseInAChosenVersion()
    {
        // Arrange
        await _harness.SaveSurveyAsync("quiz", SurveyResponsesToolHarness.Quiz());
        await _harness.SaveResponsesAsync(SurveyResponsesToolHarness.Response("own", "quiz", userId: "grader"));
        await using var session = _harness.Store.OpenSession();
        var services = _harness.Services(session);
        var user = services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext.User;
        var survey = await new SurveyStore(session).FindByIdAsync("quiz", TestContext.Current.CancellationToken);
        var rules = services.GetRequiredService<SurveyGradingRules>();

        // Act and assert
        Assert.True(await rules.HasOwnResponseAsync(user, survey, ["quiz-v1"], TestContext.Current.CancellationToken));
        Assert.False(await rules.HasOwnResponseAsync(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "someone")], "Test")), survey, ["quiz-v1"], TestContext.Current.CancellationToken));
    }
}
