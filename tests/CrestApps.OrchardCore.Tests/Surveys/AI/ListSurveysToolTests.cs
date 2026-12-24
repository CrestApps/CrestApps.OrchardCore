using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// list_surveys checks no permission, so it lists everyone's surveys even for a caller who is not signed in, and follows
/// the small-group rule of the responses list on the response count of an anonymous survey (L6).
/// </summary>
public sealed class ListSurveysToolTests : IAsyncLifetime
{
    private static readonly DateTime _day = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

    private ResultsSqliteStore _store;

    public async ValueTask InitializeAsync()
        => _store = await ResultsSqliteStore.CreateAsync();

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task ListSurveys_ForACallerWhoIsNotSignedIn_ListsEveryonesSurveys()
    {
        // Arrange
        await using (var write = _store.OpenSession())
        {
            await write.SaveAsync(NewSurvey("kims", "kim", _day.AddDays(-1)), false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
            await write.SaveAsync(NewSurvey("lees", "lee", _day), false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
            await write.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var session = _store.OpenSession();

        // Act
        var result = await InvokeAsync(session, signedIn: false);

        // Assert
        Assert.Contains("\"name\":\"kims\"", result, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"lees\"", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListSurveys_OfAnAnonymousSurveyBelowItsMinimum_HidesTheResponseCount()
    {
        // Arrange: four completed responses and one in progress, under a minimum group size of five.
        await SaveAnonymousAsync(completed: 4, inProgress: 1);
        await using var session = _store.OpenSession();

        // Act
        var result = await InvokeAsync(session);

        // Assert
        using var document = JsonDocument.Parse(result);
        var survey = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal(JsonValueKind.Null, survey.GetProperty("responses").ValueKind);
    }

    [Fact]
    public async Task ListSurveys_OfAnAnonymousSurvey_CountsOnlyTheStatusesTheListShows()
    {
        // Arrange: five completed responses (the minimum) and one lone screened-out response, which the list leaves out.
        await SaveAnonymousAsync(completed: 5, inProgress: 0, screenedOut: 1);
        await using var session = _store.OpenSession();

        // Act
        var result = await InvokeAsync(session);

        // Assert
        using var document = JsonDocument.Parse(result);
        var survey = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal(5, survey.GetProperty("responses").GetInt32());
    }

    private static Survey NewSurvey(string id, string ownerId, DateTime modifiedUtc)
        => new()
        {
            ItemId = id,
            Name = id,
            Title = id,
            OwnerId = ownerId,
            Status = SurveyStatus.Open,
            CreatedUtc = modifiedUtc,
            ModifiedUtc = modifiedUtc,
        };

    private async Task SaveAnonymousAsync(int completed, int inProgress, int screenedOut = 0)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var version = ResultsSqliteStore.Version("anon-v1", "anon", 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));
        var survey = NewSurvey("anon", "kim", _day);
        survey.PublishedVersionId = version.ItemId;
        survey.PublishedVersionNumber = 1;
        survey.Access = new SurveyAccessSettings { Anonymity = AnonymityMode.Anonymous, MinimumGroupSize = 5 };

        await using var session = _store.OpenSession();
        await session.SaveAsync(survey, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version, false, SurveysConstants.CollectionName, cancellationToken);

        var statuses = Enumerable.Repeat(SurveyResponseStatus.Completed, completed)
            .Concat(Enumerable.Repeat(SurveyResponseStatus.InProgress, inProgress))
            .Concat(Enumerable.Repeat(SurveyResponseStatus.ScreenedOut, screenedOut))
            .ToList();

        for (var index = 0; index < statuses.Count; index++)
        {
            var response = ResultsSqliteStore.Response($"anon-r{index}", version, statuses[index], _day, ("q1", new SurveyAnswer { Values = ["red"] }));
            await session.SaveAsync(response, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        }

        await session.SaveChangesAsync(cancellationToken);
    }

    private static async Task<string> InvokeAsync(ISession session, bool signedIn = true)
    {
        var user = signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "kim")], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        var surveyStore = new SurveyStore(session);

        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(new SurveyListService(session, new SurveyIndexReader(session, surveyStore)))
            .AddSingleton<ISurveyResponseQueries>(new SurveyResponseQueries(session))
            .AddSingleton(new SurveyAnonymousGroups(new SurveyResultsQueries(session), new ServiceCollection().BuildServiceProvider()))
            .BuildServiceProvider();

        var result = await new ListSurveysTool().InvokeAsync(new AIFunctionArguments { Services = services }, TestContext.Current.CancellationToken);

        return Assert.IsType<string>(result);
    }
}
