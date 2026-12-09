using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// getSurveyResults takes the filters of the Survey Results report (versions, collector, test responses), counts the
/// responses by status, compares answers across the choices of one question and adds a trend, and every count, column
/// and period of an anonymous survey follows its minimum group size as the reports do.
/// </summary>
public sealed class GetSurveyResultsFiltersTests : IAsyncLifetime
{
    private static readonly DateTime _day1 = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _day2 = new(2026, 11, 11, 12, 0, 0, DateTimeKind.Utc);

    private readonly Dictionary<string, Survey> _surveys = new(StringComparer.Ordinal);
    private ResultsSqliteStore _store;
    private bool _canRead = true;

    public async ValueTask InitializeAsync()
    {
        _store = await ResultsSqliteStore.CreateAsync();

        await SaveAnonymousAsync();
        await SaveIdentifiedAsync();
    }

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task AnAnonymousSurvey_ComparedAcrossAQuestion_LeavesOutAColumnTooFewChose()
    {
        // Act: seven chose red and two chose blue, under a minimum group size of five.
        var result = await InvokeAsync(new() { ["survey"] = "anon", ["crossTab"] = "color" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var crossTab = document.RootElement.GetProperty("crossTab");
        var column = Assert.Single(crossTab.GetProperty("columns").EnumerateArray());
        Assert.Equal("RED", column.GetProperty("answer").GetString());
        Assert.Equal(7, column.GetProperty("responses").GetInt32());
        Assert.Equal(1, crossTab.GetProperty("hiddenColumns").GetInt32());
        var size = Assert.Single(crossTab.GetProperty("tables").EnumerateArray(), table => table.GetProperty("question").GetString() == "size");
        Assert.All(size.GetProperty("rows").EnumerateArray(), row => Assert.Single(row.GetProperty("counts").EnumerateArray()));
        Assert.DoesNotContain("BLUE\",\"responses", result, StringComparison.Ordinal);

        // Of the seven who chose red, five chose small and two medium: the cell of two shows nothing.
        var rows = size.GetProperty("rows").EnumerateArray().ToDictionary(row => row.GetProperty("answer").GetString(), row => row.GetProperty("counts")[0]);
        Assert.Equal(5, rows["S"].GetInt32());
        Assert.Equal(JsonValueKind.Null, rows["M"].ValueKind);
        Assert.Equal(1, crossTab.GetProperty("hiddenCells").GetInt32());
    }

    [Fact]
    public async Task AnAnonymousSurvey_NarrowedToASmallCollector_ShowsNothing()
    {
        // Act: two responses came in through the kiosk.
        var result = await InvokeAsync(new() { ["survey"] = "anon", ["collector"] = "KIOSK" });

        // Assert
        Assert.Contains("fewer responses than its minimum group size match these filters", result, StringComparison.Ordinal);
        Assert.DoesNotContain("\"responses\"", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnknownCollector_ListsTheSurveysCollectors()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "anon", ["collector"] = "email" });

        // Assert
        Assert.StartsWith("Nothing was read", result, StringComparison.Ordinal);
        Assert.Contains("Web link (id web)", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAnonymousSurvey_TrendByDay_LeavesOutADayTooFewCompleted_InTheSitesDays()
    {
        // Act: five completed on the first day, four on the second.
        var result = await InvokeAsync(new() { ["survey"] = "anon", ["trendPeriod"] = "day" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var trend = document.RootElement.GetProperty("trend");
        var point = Assert.Single(trend.GetProperty("points").EnumerateArray());
        Assert.Equal("2026-11-10", point.GetProperty("start").GetString());
        Assert.Equal(5, point.GetProperty("count").GetInt32());
        Assert.Equal(1, trend.GetProperty("hiddenPoints").GetInt32());
        Assert.Equal("site time zone", trend.GetProperty("days").GetString());
    }

    [Fact]
    public async Task AnAnonymousSurvey_CountsByStatus_LeavesOutAStatusTooFewShare()
    {
        // Act: one screened-out response; the two kiosk responses form a group too small to list.
        var result = await InvokeAsync(new() { ["survey"] = "anon" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var byStatus = document.RootElement.GetProperty("responsesByStatus");
        Assert.Equal(7, byStatus.GetProperty("counts").GetProperty("Completed").GetInt32());
        Assert.False(byStatus.GetProperty("counts").TryGetProperty("ScreenedOut", out _));
        Assert.Contains(byStatus.GetProperty("hiddenStatuses").EnumerateArray(), status => status.GetString() == "ScreenedOut");
    }

    [Fact]
    public async Task VersionNumbers_ReadOnlyThoseVersions()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["versionNumbers"] = JsonElement.Parse("[1]") });

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(3, document.RootElement.GetProperty("responses").GetInt32());
    }

    [Fact]
    public async Task AnUnknownVersionNumber_ListsTheVersions()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["versionNumbers"] = JsonElement.Parse("[9]") });

        // Assert
        Assert.StartsWith("Nothing was read", result, StringComparison.Ordinal);
        Assert.Contains("Its versions are 2, 1", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IncludeTest_CountsTestResponsesByStatus_ButNeverInTheQuestions()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["includeTest"] = true });

        // Assert: version 2 has two real responses and a test one.
        using var document = JsonDocument.Parse(result);
        Assert.Equal(2, document.RootElement.GetProperty("responses").GetInt32());
        Assert.Equal(3, document.RootElement.GetProperty("responsesByStatus").GetProperty("counts").GetProperty("Completed").GetInt32());
    }

    [Fact]
    public async Task ATrendOfANumberQuestion_AveragesItByWeek()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["trendQuestion"] = "rating", ["trendPeriod"] = "week" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var trend = document.RootElement.GetProperty("trend");
        var point = Assert.Single(trend.GetProperty("points").EnumerateArray());
        Assert.Equal(2, point.GetProperty("count").GetInt32());
        Assert.Equal(3m, point.GetProperty("average").GetDecimal());
        Assert.Equal("user time zone", trend.GetProperty("days").GetString());
    }

    [Fact]
    public async Task ATrendOfAChoiceQuestion_IsRefused_WithTheQuestionsItCanFollow()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["trendQuestion"] = "color" });

        // Assert
        Assert.StartsWith("Nothing was read", result, StringComparison.Ordinal);
        Assert.Contains("rating", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAudience_CountsHowManyOfItsMembersCompleted_WithoutNames()
    {
        // Act: two of the three staff members completed the published version.
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["audience"] = "staff" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var participation = document.RootElement.GetProperty("participation");
        Assert.Equal(3, participation.GetProperty("members").GetInt32());
        Assert.Equal(2, participation.GetProperty("completed").GetInt32());
        Assert.DoesNotContain("member-1", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAudienceTheSurveyIsNotFor_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident", ["audience"] = "managers" });

        // Assert
        Assert.StartsWith("Nothing was read", result, StringComparison.Ordinal);
        Assert.Contains("staff", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAudienceOfAnAnonymousSurvey_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "anon", ["audience"] = "staff" });

        // Assert
        Assert.Contains("anonymous, so it does not record who responded", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutViewResponses_NothingIsRead()
    {
        // Arrange
        _canRead = false;

        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident" });

        // Assert
        Assert.Contains("isn't allowed to read its results", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ForSomeoneNotSignedIn_TheToolRefuses()
    {
        // Act
        var result = await InvokeAsync(new() { ["survey"] = "ident" }, signedIn: false);

        // Assert
        Assert.Contains("signed-in", result, StringComparison.Ordinal);
    }

    private async Task SaveAnonymousAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var version = ResultsSqliteStore.Version("anon-v1", "anon", 1,
            ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"),
            ResultsSqliteStore.ChoiceQuestion("q2", "size", "s", "m"));
        var survey = Survey("anon", version, AnonymityMode.Anonymous);

        await using var session = _store.OpenSession();
        await session.SaveAsync(survey, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(new SurveyCollector { ItemId = "web", SurveyId = "anon", Name = "Web link" }, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(new SurveyCollector { ItemId = "kiosk", SurveyId = "anon", Name = "Kiosk" }, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        // Web link: five red and small on the first day, two blue and medium on the second. Kiosk: two red and medium on
        // the second day.
        var answers = new List<(string Id, string Collector, DateTime Day, string Color, string Size)>();
        answers.AddRange(Enumerable.Range(0, 5).Select(index => ($"anon-web-red{index}", "web", _day1, "red", "s")));
        answers.AddRange(Enumerable.Range(0, 2).Select(index => ($"anon-web-blue{index}", "web", _day2, "blue", "m")));
        answers.AddRange(Enumerable.Range(0, 2).Select(index => ($"anon-kiosk{index}", "kiosk", _day2, "red", "m")));

        foreach (var (id, collector, day, color, size) in answers)
        {
            var response = ResultsSqliteStore.Response(id, version, SurveyResponseStatus.Completed, day, ("q1", new SurveyAnswer { Values = [color] }), ("q2", new SurveyAnswer { Values = [size] }));
            response.CollectorId = collector;
            await session.SaveAsync(response, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        }

        var screenedOut = ResultsSqliteStore.Response("anon-screened", version, SurveyResponseStatus.ScreenedOut, _day1);
        screenedOut.CollectorId = "web";
        await session.SaveAsync(screenedOut, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    private async Task SaveIdentifiedAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var version1 = ResultsSqliteStore.Version("ident-v1", "ident", 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));
        var version2 = ResultsSqliteStore.Version("ident-v2", "ident", 2, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"), ResultsSqliteStore.NumberQuestion("q3", "rating"));
        var survey = Survey("ident", version2, AnonymityMode.Identified);
        survey.Access.Audience = SurveyAudienceMode.Audiences;
        survey.Access.AudienceIds = ["staff"];

        await using var session = _store.OpenSession();
        await session.SaveAsync(survey, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version1, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version2, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        for (var index = 0; index < 3; index++)
        {
            await session.SaveAsync(ResultsSqliteStore.Response($"ident-a{index}", version1, SurveyResponseStatus.Completed, _day1, ("q1", new SurveyAnswer { Values = ["red"] })), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        }

        var first = ResultsSqliteStore.Response("ident-b0", version2, SurveyResponseStatus.Completed, _day1, ("q1", new SurveyAnswer { Values = ["red"] }), ("q3", new SurveyAnswer { Number = 4 }));
        first.UserId = "member-1";
        var second = ResultsSqliteStore.Response("ident-b1", version2, SurveyResponseStatus.Completed, _day2, ("q1", new SurveyAnswer { Values = ["blue"] }), ("q3", new SurveyAnswer { Number = 2 }));
        second.UserId = "member-2";
        await session.SaveAsync(first, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        await session.SaveAsync(second, false, SurveysConstants.ResponsesCollectionName, cancellationToken);

        var test = ResultsSqliteStore.Response("ident-test", version2, SurveyResponseStatus.Completed, _day2, ("q1", new SurveyAnswer { Values = ["blue"] }), ("q3", new SurveyAnswer { Number = 5 }));
        test.IsTest = true;
        await session.SaveAsync(test, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    private Survey Survey(string id, SurveyVersion published, AnonymityMode anonymity)
    {
        var survey = new Survey
        {
            ItemId = id,
            Name = id,
            Title = id,
            Status = SurveyStatus.Open,
            PublishedVersionId = published.ItemId,
            PublishedVersionNumber = published.Number,
            Access = new SurveyAccessSettings { Anonymity = anonymity, MinimumGroupSize = 5 },
        };

        _surveys[id] = survey;

        return survey;
    }

    private async Task<string> InvokeAsync(Dictionary<string, object> values, bool signedIn = true)
    {
        var user = signedIn ? TestSecurity.User("kim") : new ClaimsPrincipal(new ClaimsIdentity());
        await using var session = _store.OpenSession();

        var manager = new Mock<ISurveyManager>();
        manager.Setup(item => item.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => _surveys.GetValueOrDefault(id));
        manager.Setup(item => item.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string name, CancellationToken _) => _surveys.GetValueOrDefault(name));

        var authorization = new Mock<ISurveyAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Survey>(), SurveyOperation.ViewResponses, It.IsAny<CancellationToken>())).ReturnsAsync(() => _canRead);

        var options = new SurveyControlOptions();
        options.Controls[ResultsTestControlHandler.Name] = new SurveyControlDescriptor
        {
            Name = ResultsTestControlHandler.Name,
            Capabilities = SurveyControlCapabilities.Answerable | SurveyControlCapabilities.UsesChoices | SurveyControlCapabilities.Aggregatable,
        };

        var registry = new SurveyControlRegistry(Options.Create(options), [new ResultsTestControlHandler()], [], [new ChoiceAnalyzer()]);
        var empty = new ServiceCollection().BuildServiceProvider();
        var versionStore = new SurveyVersionStore(session);
        var queries = new SurveyResultsQueries(session);
        var audiences = new Mock<IUserAudienceService>();
        audiences.Setup(service => service.GetMembersAsync("staff", 0, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((3, ["member-1", "member-2", "member-3"]));
        var withAudiences = new ServiceCollection().AddSingleton(audiences.Object).BuildServiceProvider();
        var weekStart = new Mock<ISurveyWeekStartProvider>();
        weekStart.Setup(provider => provider.GetFirstDayOfWeekAsync()).ReturnsAsync(DayOfWeek.Monday);

        var reader = new SurveyResultsReader(
            manager.Object,
            new ResultsVersionCache(versionStore),
            authorization.Object,
            new SurveyAnswerAggregates(session),
            registry,
            siteService: null,
            new SurveyResultsSelector(versionStore, empty),
            new SurveyShownCounts(queries, new SurveyAnonymousGroups(queries, empty)),
            new SurveyResultsTrends(queries, weekStart.Object, new FixedOffsetLocalClock(() => _day2, TimeSpan.FromHours(-5)), registry, empty),
            new SurveyCollectorStore(session),
            Options.Create(new SurveyContextKindOptions()),
            new SurveyAudienceParticipation(queries, withAudiences));

        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(reader)
            .BuildServiceProvider();

        var arguments = new AIFunctionArguments(values) { Services = services };

        return Assert.IsType<string>(await new GetSurveyResultsTool().InvokeAsync(arguments, TestContext.Current.CancellationToken));
    }

    // The analyzers' small-group rule (SurveyAnalyzerBase) with the counts of each choice.
    private sealed class ChoiceAnalyzer : SurveyAnalyzerBase
    {
        public ChoiceAnalyzer()
            : base(RecipeRoundTrip.Localizer<ChoiceAnalyzer>())
        {
        }

        public override string ControlType => ResultsTestControlHandler.Name;

        protected override async Task FillAsync(SurveyQuestion question, SurveyQuestionSummary summary, SurveyAnalysisContext context, CancellationToken cancellationToken)
        {
            var counts = await context.Aggregates.CountChoicesAsync(context.Filter, question.Id, cancellationToken);

            summary.ChoiceCounts = counts.GetValueOrDefault(string.Empty)?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? [];
        }

        protected override IEnumerable<ReportSection> BuildSections(SurveyQuestion question, string title, SurveyQuestionSummary summary, SurveyAnalysisContext context)
            => [];
    }
}
