using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// A real SQLite store and the Core services the response, grading and template AI tools use, with doubles for the
/// permissions, the grading queue and the response service: each test says what the caller may do.
/// </summary>
internal sealed class SurveyResponsesToolHarness : IAsyncDisposable
{
    public static readonly DateTime Day = new(2026, 11, 10, 15, 30, 0, DateTimeKind.Utc);

    private SurveyResponsesToolHarness()
    {
    }

    public ResultsSqliteStore Store { get; private set; }

    public ScoringVersionCache Versions { get; } = new();

    /// <summary>
    /// Gets the operations the caller may do on every survey.
    /// </summary>
    public HashSet<SurveyOperation> Operations { get; } = [];

    /// <summary>
    /// Gets the names of the site-wide permissions the caller has.
    /// </summary>
    public HashSet<string> Permissions { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a value indicating whether the grading queue lets the caller grade.
    /// </summary>
    public bool CanGrade { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the score change checks allow changing given scores.
    /// </summary>
    public bool AllowsScoreChanges { get; set; } = true;

    /// <summary>
    /// Gets the response service double, which voids and deletes.
    /// </summary>
    public Mock<ISurveyResponseService> Responses { get; } = new();

    /// <summary>
    /// Gets the grading queue double.
    /// </summary>
    public Mock<ISurveyGradingQueue> Queue { get; } = new();

    public static async Task<SurveyResponsesToolHarness> CreateAsync()
    {
        var harness = new SurveyResponsesToolHarness
        {
            Store = await ResultsSqliteStore.CreateAsync(),
        };

        // The results store maps no template index; its table is there (SurveysIndexSchema).
        harness.Store.Store.RegisterIndexes([new CrestApps.OrchardCore.Surveys.Core.Indexes.SurveyTemplateIndexProvider()], SurveysConstants.CollectionName);

        harness.Responses
            .Setup(service => service.VoidAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResponseResult());
        harness.Responses
            .Setup(service => service.DeleteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResponseResult());
        harness.Queue
            .Setup(queue => queue.CanGradeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => harness.CanGrade);
        harness.Queue
            .Setup(queue => queue.CanOpenAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => harness.CanGrade);

        return harness;
    }

    public async ValueTask DisposeAsync()
        => await Store.DisposeAsync();

    /// <summary>
    /// Builds a quiz with an automatic question q1 (2 points) and an essay (4 points) that needs a person.
    /// </summary>
    public static SurveyDefinition Quiz()
        => ScoringDefinitions.Quiz(("q1", 2m), ("essay", 4m));

    /// <summary>
    /// Saves a survey with one published version of a definition.
    /// </summary>
    public async Task<Survey> SaveSurveyAsync(string id, SurveyDefinition definition, bool anonymous = false, int minimum = 5, Action<Survey> configure = null)
    {
        var version = new SurveyVersion { ItemId = id + "-v1", SurveyId = id, Number = 1, Definition = definition, PublishedUtc = Day.AddDays(-10) };
        var survey = new Survey
        {
            ItemId = id,
            Name = id,
            Title = id.ToUpperInvariant(),
            Kind = SurveyKinds.Quiz,
            Status = SurveyStatus.Open,
            Draft = definition,
            PublishedVersionId = version.ItemId,
            PublishedVersionNumber = 1,
            CreatedUtc = Day.AddDays(-20),
            ModifiedUtc = Day.AddDays(-20),
        };

        if (anonymous)
        {
            survey.Access = new SurveyAccessSettings { Anonymity = AnonymityMode.Anonymous, MinimumGroupSize = minimum };
        }

        configure?.Invoke(survey);
        Versions.Versions[version.ItemId] = version;

        await using var session = Store.OpenSession();
        await session.SaveAsync(survey, false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
        await session.SaveAsync(version, false, SurveysConstants.CollectionName, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return survey;
    }

    /// <summary>
    /// Saves responses of a survey's first version.
    /// </summary>
    public async Task SaveResponsesAsync(params SurveyResponse[] responses)
    {
        await using var session = Store.OpenSession();

        foreach (var response in responses)
        {
            await session.SaveAsync(response, false, SurveysConstants.ResponsesCollectionName, TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Builds a response of a survey: q1 answered with points, the essay waiting for a person when completed.
    /// </summary>
    public static SurveyResponse Response(string id, string surveyId, SurveyResponseStatus status = SurveyResponseStatus.Completed, string userId = null, int minutes = 0, decimal q1 = 2m)
    {
        var response = new SurveyResponse
        {
            ItemId = id,
            SurveyId = surveyId,
            SurveyVersionId = surveyId + "-v1",
            VersionNumber = 1,
            Number = "R-" + id,
            Status = status,
            UserId = userId,
            CollectorId = "collector1",
            StartedUtc = Day.AddMinutes(minutes - 7),
            LastActivityUtc = Day.AddMinutes(minutes),
            CompletedUtc = status == SurveyResponseStatus.InProgress ? null : Day.AddMinutes(minutes),
            ModifiedUtc = Day.AddMinutes(minutes),
        };

        response.Answers["q1"] = new SurveyAnswer { Number = q1, Values = ["x"] };
        response.Answers["essay"] = new SurveyAnswer { Values = ["manual"] };

        if (status == SurveyResponseStatus.Completed)
        {
            new SurveyScoringEngine(new ScoringFakeRegistry(), new NullSurveyScoreFormulaEvaluator(), new NullSurveyHiddenQuestionResolver())
                .Score(Quiz(), response);
        }

        return response;
    }

    /// <summary>
    /// Loads a response in a new session.
    /// </summary>
    public async Task<SurveyResponse> LoadAsync(string id)
    {
        await using var session = Store.OpenSession();

        return await new SurveyResponseStore(session).FindByIdAsync(id, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Builds the services of a tool call by a user.
    /// </summary>
    public IServiceProvider Services(ISession session, string userId = "grader", bool signedIn = true)
    {
        var user = signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userId)], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => Permissions.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var responseStore = new SurveyResponseStore(session);
        var surveyStore = new SurveyStore(session);
        var clock = new TestClock(Day.AddDays(1));
        var services = new ServiceCollection();

        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } });
        services.AddSingleton(session);
        services.AddSingleton(surveyStore);
        services.AddSingleton<ICatalog<Survey>>(surveyStore);
        services.AddSingleton(responseStore);
        services.AddSingleton<ICatalog<SurveyResponse>>(responseStore);
        services.AddSingleton(new SurveyCollectorStore(session));
        services.AddSingleton(new SurveyVersionStore(session));
        services.AddSingleton(new SurveyTemplateStore(session));
        services.AddSingleton<ISurveyVersionCache>(Versions);
        services.AddSingleton(new SurveyRuntimeVersions(Versions));
        services.AddSingleton<ISurveyControlRegistry>(new ScoringFakeRegistry());
        services.AddSingleton(new SurveyResultsQueries(session));
        services.AddSingleton(provider => new SurveyAnonymousGroups(provider.GetRequiredService<SurveyResultsQueries>(), provider));
        services.AddSingleton(provider => new SurveyResponseList(session, provider.GetRequiredService<SurveyAnonymousGroups>(), provider));
        services.AddSingleton(provider => new SurveyRespondentNames(provider, new RuntimeLocalizer<SurveyRespondentNames>()));
        services.AddSingleton(provider => new SurveyAnonymousDays(provider));
        services.AddSingleton<ISurveyAuthorizationService>(new AllowedOperations(Operations));
        services.AddSingleton(authorizationService.Object);
        services.AddSingleton(new SurveyScoreChangeChecks([new ScoreChangeCheck(() => AllowsScoreChanges)]));
        services.AddSingleton(provider => new SurveyGradingRules(provider));
        services.AddSingleton<ISurveyResponseQueries>(new SurveyResponseQueries(session));
        services.AddSingleton(Queue.Object);
        services.AddSingleton<ISurveyGradingService>(new SurveyGradingService(
            responseStore,
            surveyStore,
            Versions,
            new SurveyScoringEngine(new ScoringFakeRegistry(), new NullSurveyScoreFormulaEvaluator(), new NullSurveyHiddenQuestionResolver()),
            new SurveyResponseQueries(session),
            new YesSqlSurveyResponseCommitter(session),
            new ScoringDispatcher(),
            clock));
        services.AddSingleton(Responses.Object);
        services.AddSingleton(new SurveyResponseCounter(responseStore));
        services.AddSingleton<SurveyMyResponses>();

        // No IClock in the container: the days of an anonymous survey fall back to UTC (SurveyAnonymousDays), and the
        // test clock has no time zones.
        var manager = new Mock<ISurveyManager>();
        manager
            .Setup(service => service.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken cancellationToken) => surveyStore.FindByIdAsync(id, cancellationToken).AsTask().GetAwaiter().GetResult());
        manager
            .Setup(service => service.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken cancellationToken) => surveyStore.FindByNameAsync(name, cancellationToken).AsTask().GetAwaiter().GetResult());
        services.AddSingleton(manager.Object);
        services.AddSingleton(provider => new SurveyTemplateEditor(
            provider.GetRequiredService<SurveyTemplateStore>(),
            surveyStore,
            provider.GetRequiredService<ISurveyAuthorizationService>(),
            clock,
            new RuntimeLocalizer<SurveyTemplateEditor>()));

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Calls a tool with JSON arguments.
    /// </summary>
    public static async Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, string json = "{}")
    {
        using var document = JsonDocument.Parse(json);
        var arguments = new AIFunctionArguments(document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => (object)property.Value.Clone()))
        {
            Services = services,
        };

        return Assert.IsType<string>(await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken));
    }

    private sealed class AllowedOperations : ISurveyAuthorizationService
    {
        private readonly HashSet<SurveyOperation> _operations;

        public AllowedOperations(HashSet<SurveyOperation> operations)
        {
            _operations = operations;
        }

        public Task<bool> AuthorizeAsync(ClaimsPrincipal user, Survey survey, SurveyOperation operation, CancellationToken cancellationToken = default)
            => Task.FromResult(survey is not null && _operations.Contains(operation));
    }

    private sealed class ScoreChangeCheck : ISurveyScoreChangeCheck
    {
        private readonly Func<bool> _allows;

        public ScoreChangeCheck(Func<bool> allows)
        {
            _allows = allows;
        }

        public Task<bool> AllowsAsync(ClaimsPrincipal user, Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
            => Task.FromResult(_allows());
    }
}
