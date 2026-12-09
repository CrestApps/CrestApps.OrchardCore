using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Surveys.AI;

/// <summary>
/// listSurveyVersions, compareSurveyVersions and restoreSurveyVersion work as the survey's Versions page does: Manage
/// on the survey (Restore also Publish), local times, response counts that follow an anonymous survey's small-group
/// rule, the differ's changes, and a restore that needs the draft stamp and is recorded in the audit trail.
/// </summary>
public sealed class SurveyVersionToolsTests : IAsyncLifetime
{
    private static readonly DateTime _draftStamp = new(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc);

    private readonly Mock<ISurveyPublisher> _publisher = new();
    private readonly Mock<ISurveyAuditTrail> _auditTrail = new();
    private readonly Dictionary<string, Survey> _surveys = new(StringComparer.Ordinal);
    private ResultsSqliteStore _store;
    private bool _canManage = true;
    private bool _canPublish = true;

    public async ValueTask InitializeAsync()
    {
        _store = await ResultsSqliteStore.CreateAsync();

        await SaveSurveyAsync("ident", AnonymityMode.Identified, version1Responses: 3, version2Responses: 1);
        await SaveSurveyAsync("anon", AnonymityMode.Anonymous, version1Responses: 5, version2Responses: 2);
    }

    public async ValueTask DisposeAsync()
        => await _store.DisposeAsync();

    [Fact]
    public async Task List_GivesNumbersNotesLocalTimesAndCounts_NewestFirst()
    {
        // Act
        var result = await InvokeAsync(new ListSurveyVersionsTool(), new() { ["survey"] = "ident" });

        // Assert
        using var document = JsonDocument.Parse(result);
        var items = document.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([2, 1], items.Select(item => item.GetProperty("number").GetInt32()));
        Assert.Equal("Second", items[0].GetProperty("notes").GetString());
        Assert.True(items[0].GetProperty("live").GetBoolean());

        // Published 1 November 2026 at midnight UTC, shown in the user's time zone (UTC-5), never in UTC.
        Assert.Equal("2026-10-31T19:00:00-05:00", items[1].GetProperty("published").GetString());
        Assert.Equal(1, items[0].GetProperty("responses").GetInt32());
        Assert.Equal(3, items[1].GetProperty("responses").GetInt32());
        Assert.Equal(_draftStamp.Ticks.ToString(CultureInfo.InvariantCulture), document.RootElement.GetProperty("draft").GetProperty("draftStamp").GetString());
    }

    [Fact]
    public async Task List_OfAnAnonymousSurvey_HidesTheCountOfAVersionTooFewAnswered()
    {
        // Act
        var result = await InvokeAsync(new ListSurveyVersionsTool(), new() { ["survey"] = "anon" });

        // Assert: version 2 has two completed responses under a minimum group size of five.
        using var document = JsonDocument.Parse(result);
        var items = document.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("responses").ValueKind);
        Assert.Equal(5, items[1].GetProperty("responses").GetInt32());
    }

    [Fact]
    public async Task Compare_AVersionWithTheDraft_SaysWhatChanged()
    {
        // Act
        var result = await InvokeAsync(new CompareSurveyVersionsTool(), new() { ["survey"] = "ident", ["from"] = "1" });

        // Assert: the draft adds a question to version 1.
        using var document = JsonDocument.Parse(result);
        Assert.Equal("version 1", document.RootElement.GetProperty("from").GetString());
        Assert.Equal("draft", document.RootElement.GetProperty("to").GetString());
        Assert.Contains(document.RootElement.GetProperty("changes").EnumerateArray(), change =>
            change.GetProperty("kind").GetString() == nameof(SurveyChangeKind.Added) && change.GetProperty("target").GetString() == "question");
    }

    [Fact]
    public async Task Compare_AnUnknownVersion_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new CompareSurveyVersionsTool(), new() { ["survey"] = "ident", ["from"] = "9" });

        // Assert
        Assert.StartsWith("Nothing was compared", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_CopiesTheVersionWithTheDraftStamp_AndRecordsIt()
    {
        // Arrange
        _publisher.Setup(publisher => publisher.RestoreAsync("ident", "ident-v1", _draftStamp, It.IsAny<CancellationToken>())).ReturnsAsync(SurveyErrorCode.None);

        // Act
        var result = await InvokeAsync(new RestoreSurveyVersionTool(), new() { ["survey"] = "ident", ["version"] = "1", ["draftStamp"] = _draftStamp.Ticks.ToString(CultureInfo.InvariantCulture) });

        // Assert
        using var document = JsonDocument.Parse(result);
        Assert.Equal(1, document.RootElement.GetProperty("restored").GetInt32());
        _auditTrail.Verify(trail => trail.RecordAsync(
            SurveyAuditEvents.SurveyRestored,
            It.Is<SurveyAuditEntry>(entry => entry.SurveyId == "ident" && entry.VersionNumber == 1 && entry.ActorId == "kim-id"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Restore_WhenTheDraftChangedSince_ReplacesNothing()
    {
        // Arrange
        _publisher.Setup(publisher => publisher.RestoreAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).ReturnsAsync(SurveyErrorCode.Busy);

        // Act
        var result = await InvokeAsync(new RestoreSurveyVersionTool(), new() { ["survey"] = "ident", ["version"] = "1", ["draftStamp"] = _draftStamp.AddMinutes(-1).Ticks.ToString(CultureInfo.InvariantCulture) });

        // Assert
        Assert.StartsWith("Nothing was restored", result, StringComparison.Ordinal);
        Assert.Contains("someone changed", result, StringComparison.Ordinal);
        _auditTrail.Verify(trail => trail.RecordAsync(It.IsAny<string>(), It.IsAny<SurveyAuditEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Restore_WithoutADraftStamp_IsRefused()
    {
        // Act
        var result = await InvokeAsync(new RestoreSurveyVersionTool(), new() { ["survey"] = "ident", ["version"] = "1" });

        // Assert
        Assert.StartsWith("Nothing was restored", result, StringComparison.Ordinal);
        _publisher.Verify(publisher => publisher.RestoreAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Restore_WithoutPublish_IsRefused()
    {
        // Arrange: the Versions page's Restore needs Manage and Publish.
        _canPublish = false;

        // Act
        var result = await InvokeAsync(new RestoreSurveyVersionTool(), new() { ["survey"] = "ident", ["version"] = "1", ["draftStamp"] = _draftStamp.Ticks.ToString(CultureInfo.InvariantCulture) });

        // Assert
        Assert.StartsWith("Nothing was restored", result, StringComparison.Ordinal);
        _publisher.Verify(publisher => publisher.RestoreAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("list")]
    [InlineData("compare")]
    public async Task WithoutManage_NothingIsRead(string tool)
    {
        // Arrange
        _canManage = false;

        // Act
        var result = tool == "list"
            ? await InvokeAsync(new ListSurveyVersionsTool(), new() { ["survey"] = "ident" })
            : await InvokeAsync(new CompareSurveyVersionsTool(), new() { ["survey"] = "ident", ["from"] = "1" });

        // Assert
        Assert.StartsWith("Nothing was", result, StringComparison.Ordinal);
        Assert.Contains("isn't allowed", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ForSomeoneNotSignedIn_TheToolsRefuse()
    {
        // Act
        var result = await InvokeAsync(new ListSurveyVersionsTool(), new() { ["survey"] = "ident" }, signedIn: false);

        // Assert
        Assert.Contains("signed-in", result, StringComparison.Ordinal);
    }

    private async Task SaveSurveyAsync(string id, AnonymityMode anonymity, int version1Responses, int version2Responses)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var version1 = ResultsSqliteStore.Version(id + "-v1", id, 1, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));
        version1.Notes = "First";
        version1.PublishedBy = "kim";
        var version2 = ResultsSqliteStore.Version(id + "-v2", id, 2, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"));
        version2.Notes = "Second";
        version2.PublishedBy = "kim";
        version2.PublishedUtc = version2.PublishedUtc.AddDays(10);

        var draft = ResultsSqliteStore.Version("draft", id, 3, ResultsSqliteStore.ChoiceQuestion("q1", "color", "red", "blue"), ResultsSqliteStore.NumberQuestion("q2", "age")).Definition;
        var survey = new Survey
        {
            ItemId = id,
            Name = id,
            Title = id,
            Status = SurveyStatus.Open,
            PublishedVersionId = version2.ItemId,
            PublishedVersionNumber = 2,
            Draft = draft,
            DraftModifiedUtc = _draftStamp,
            HasUnpublishedChanges = true,
            Access = new SurveyAccessSettings { Anonymity = anonymity, MinimumGroupSize = 5 },
        };

        _surveys[id] = survey;

        await using var session = _store.OpenSession();
        await session.SaveAsync(survey, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version1, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveAsync(version2, false, SurveysConstants.CollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        var day = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

        for (var index = 0; index < version1Responses; index++)
        {
            await session.SaveAsync(ResultsSqliteStore.Response($"{id}-a{index}", version1, SurveyResponseStatus.Completed, day, ("q1", new SurveyAnswer { Values = ["red"] })), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        }

        for (var index = 0; index < version2Responses; index++)
        {
            await session.SaveAsync(ResultsSqliteStore.Response($"{id}-b{index}", version2, SurveyResponseStatus.Completed, day, ("q1", new SurveyAnswer { Values = ["blue"] })), false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        }

        // A test response never counts.
        var test = ResultsSqliteStore.Response($"{id}-test", version2, SurveyResponseStatus.Completed, day, ("q1", new SurveyAnswer { Values = ["blue"] }));
        test.IsTest = true;
        await session.SaveAsync(test, false, SurveysConstants.ResponsesCollectionName, cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    private async Task<string> InvokeAsync(AIFunction tool, Dictionary<string, object> values, bool signedIn = true)
    {
        var user = signedIn ? TestSecurity.User("kim") : new ClaimsPrincipal(new ClaimsIdentity());
        await using var session = _store.OpenSession();

        var manager = new Mock<ISurveyManager>();
        manager.Setup(item => item.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => _surveys.GetValueOrDefault(id));
        manager.Setup(item => item.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string name, CancellationToken _) => _surveys.GetValueOrDefault(name));

        var authorization = new Mock<ISurveyAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Survey>(), SurveyOperation.Manage, It.IsAny<CancellationToken>())).ReturnsAsync(() => _canManage);
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<Survey>(), SurveyOperation.Publish, It.IsAny<CancellationToken>())).ReturnsAsync(() => _canPublish);

        var versionStore = new SurveyVersionStore(session);
        var queries = new SurveyResultsQueries(session);
        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } })
            .AddSingleton(manager.Object)
            .AddSingleton(authorization.Object)
            .AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => _draftStamp, TimeSpan.FromHours(-5)))
            .AddSingleton(new SurveyVersionHistory(versionStore, new ResultsVersionCache(versionStore), _publisher.Object, _auditTrail.Object))
            .AddSingleton(queries)
            .AddSingleton(new SurveyShownCounts(queries, new SurveyAnonymousGroups(queries, new ServiceCollection().BuildServiceProvider())))
            .AddSingleton<ISurveyDefinitionDiffer>(new SurveyDefinitionDiffer())
            .BuildServiceProvider();

        var arguments = new AIFunctionArguments(values) { Services = services };

        return Assert.IsType<string>(await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken));
    }
}
