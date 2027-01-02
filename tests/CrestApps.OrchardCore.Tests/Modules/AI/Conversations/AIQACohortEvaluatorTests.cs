using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes.AIChat;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Indexes;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Workflows.Services;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// QA cohorts on a real SQLite store: every closed conversation of the cohort is scored once, whenever it closes.
/// </summary>
public sealed class AIQACohortEvaluatorTests : IAsyncLifetime
{
    private const string ProfileId = "profile-1";

    private static readonly DateTime _start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"ai-qa-cohorts-{Guid.NewGuid():N}.db");
    private readonly YesSqlStoreOptions _options = new();
    private readonly HashSet<string> _failing = new(StringComparer.Ordinal);
    private readonly List<string> _judged = [];
    private readonly List<string> _events = [];

    private DateTime _now = _start;
    private bool _hasJudge = true;
    private Func<Task> _whileJudging;
    private Func<ISession, Task> _whileJudgingIn;
    private Func<ISession, Task> _onEvent;
    private IStore _store;

    private AIQACohort _cohort = new()
    {
        ItemId = "cohort-1",
        Name = "Support",
        Enabled = true,
        ProfileIds = [ProfileId],
        SamplePercent = 100,
        PassingScore = 70,
        CheckKnowledge = false,
        CreatedUtc = _start,
        CursorUtc = _start,
    };

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = Options.Create(_options);

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new AIChatSessionIndexProvider(options), new AIConversationEvaluationIndexProvider(options), new AIQACohortIndexProvider(options)], _options.AICollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(_options.AICollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

        await schemaBuilder.CreateAIChatSessionIndexSchemaAsync(_options);
        await AIConversationEvaluationIndexSchema.CreateAsync(schemaBuilder, _options);
        await AIQACohortIndexSchema.CreateAsync(schemaBuilder, _options);
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ClosedConversations_AreScoredOnce()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await SaveConversationAsync("b", _start.AddMinutes(2), isClosed: true);

        // Act
        await PassAsync(_start.AddMinutes(20));
        await PassAsync(_start.AddMinutes(30));

        // Assert
        Assert.Equal(["a", "b"], _judged);
        Assert.Equal(["a", "b"], await ListScoredAsync());
        Assert.Equal(_start.AddMinutes(2), _cohort.CursorUtc);
    }

    [Fact]
    public async Task AConversationThatClosesAfterTheCursorPassedIt_IsScoredWhenItCloses()
    {
        // Arrange
        await SaveConversationAsync("still-open", _start.AddMinutes(1), isClosed: false);
        await SaveConversationAsync("closed", _start.AddMinutes(2), isClosed: true);
        await PassAsync(_start.AddMinutes(20));

        Assert.Equal(["closed"], _judged);

        // Act
        // Closing leaves the last activity as it was, behind the cursor.
        await CloseConversationAsync("still-open", _start.AddMinutes(25));
        await PassAsync(_start.AddMinutes(30));
        await PassAsync(_start.AddMinutes(40));

        // Assert
        Assert.Equal(["closed", "still-open"], _judged);
        Assert.Empty(_cohort.Progress.Pending);
    }

    [Fact]
    public async Task AConversationThatContinuesAfterTheCursorPassedIt_IsScoredOnce()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: false);
        await PassAsync(_start.AddMinutes(20));

        // Act
        await CloseConversationAsync("a", _start.AddMinutes(26), lastActivityUtc: _start.AddMinutes(25));
        await PassAsync(_start.AddMinutes(40));
        await PassAsync(_start.AddMinutes(50));

        // Assert
        Assert.Equal(["a"], _judged);
        Assert.Empty(_cohort.Progress.Pending);
    }

    [Fact]
    public async Task ConversationsWithTheSameLastActivity_AreAllScored_AcrossBatches()
    {
        // Arrange
        var count = AIQACohortEvaluator.BatchSize + 7;

        for (var i = 0; i < count; i++)
        {
            await SaveConversationAsync($"session-{i:000}", _start.AddMinutes(1), isClosed: true);
        }

        // Act
        await PassAsync(_start.AddMinutes(20));

        Assert.Equal(AIQACohortEvaluator.BatchSize, _judged.Count);

        await PassAsync(_start.AddMinutes(30));
        await PassAsync(_start.AddMinutes(40));

        // Assert
        Assert.Equal(count, _judged.Count);
        Assert.Equal(count, _judged.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task AConversationOfTheSecondOfTheCursor_SavedLater_IsScored()
    {
        // Arrange
        await SaveConversationAsync("first", _start.AddMinutes(1).AddMilliseconds(700), isClosed: true);
        await PassAsync(_start.AddMinutes(20));

        // Act
        await SaveConversationAsync("second", _start.AddMinutes(1).AddMilliseconds(200), isClosed: true);
        await PassAsync(_start.AddMinutes(30));

        // Assert
        Assert.Equal(["first", "second"], _judged);
    }

    [Fact]
    public async Task AConversationThatFailed_IsTriedAgain_WithoutScoringTheOthersAgain()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await SaveConversationAsync("b", _start.AddMinutes(2), isClosed: true);
        _failing.Add("a");
        await PassAsync(_start.AddMinutes(20));

        Assert.Equal(["b"], await ListScoredAsync());

        // Act
        _failing.Clear();
        await PassAsync(_start.AddMinutes(25));

        // It waits before it is tried again.
        Assert.Equal(["a", "b"], _judged);

        await PassAsync(_start.AddMinutes(31));
        await PassAsync(_start.AddMinutes(45));

        // Assert
        Assert.Equal(["a", "b", "a"], _judged);
        Assert.Equal(["a", "b"], await ListScoredAsync());
        Assert.Empty(_cohort.Progress.Pending);
    }

    [Fact]
    public async Task AConversationThatKeepsFailing_IsGivenUp()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        _failing.Add("a");

        // Act
        for (var day = 1; day <= AIQACohortEvaluator.MaxAttempts + 3; day++)
        {
            await PassAsync(_start.AddDays(day * 2));
        }

        // Assert
        Assert.Equal(AIQACohortEvaluator.MaxAttempts, _judged.Count);
        Assert.Empty(_cohort.Progress.Pending);
        Assert.Empty(await ListScoredAsync());
    }

    [Fact]
    public async Task WhenNoDeploymentCanJudge_ConversationsAreScoredLater()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        _hasJudge = false;
        await PassAsync(_start.AddMinutes(20));

        // Act
        _hasJudge = true;
        await PassAsync(_start.AddMinutes(31));

        // Assert
        Assert.Equal(["a"], await ListScoredAsync());
    }

    [Fact]
    public async Task WhenTheJudgeIsDown_TheCursorWaits()
    {
        // Arrange
        for (var i = 0; i < 20; i++)
        {
            await SaveConversationAsync($"session-{i:000}", _start.AddMinutes(1).AddSeconds(i), isClosed: true);
        }

        _hasJudge = false;

        // Act
        await PassAsync(_start.AddMinutes(20));

        // Assert
        Assert.Equal(5, _judged.Count);
        Assert.Equal(_start.AddMinutes(1).AddSeconds(4), _cohort.CursorUtc);

        // Act
        _hasJudge = true;
        await PassAsync(_start.AddMinutes(31));

        // Assert
        Assert.Equal(20, (await ListScoredAsync()).Length);
        Assert.Equal(25, _judged.Count);
    }

    [Fact]
    public async Task ACohortSavedWithOnlyACursor_LosesNoConversation_AndScoresNoneAgain()
    {
        // Arrange
        // What the version before left behind: a cursor that passed all three, and one evaluation.
        await SaveConversationAsync("scored", _start.AddDays(3), isClosed: true);
        await SaveConversationAsync("closed-late", _start.AddDays(3).AddMinutes(-5), isClosed: true);
        await SaveConversationAsync("still-open", _start.AddDays(1), isClosed: false);
        await SaveEvaluationAsync("scored", _cohort.GetLabel());

        _cohort.CursorUtc = _start.AddDays(3);
        _cohort.Progress = null;

        // Act
        await PassAsync(_start.AddDays(3).AddMinutes(20));

        Assert.Equal(["closed-late"], _judged);

        await CloseConversationAsync("still-open", _start.AddDays(3).AddMinutes(25));
        await PassAsync(_start.AddDays(3).AddMinutes(30));
        await PassAsync(_start.AddDays(3).AddMinutes(40));

        // Assert
        Assert.Equal(["closed-late", "still-open"], _judged);
    }

    [Fact]
    public async Task ANewCohort_ScoresOnlyTheConversationsThatCloseAfterItWasCreated()
    {
        // Arrange
        await SaveConversationAsync("closed-before", _start.AddHours(-2), isClosed: true, closedUtc: _start.AddHours(-1));
        await SaveConversationAsync("closed-after", _start.AddHours(-2), isClosed: true, closedUtc: _start.AddMinutes(3));

        // Act
        await PassAsync(_start.AddMinutes(10));
        await PassAsync(_start.AddMinutes(20));

        // Assert
        Assert.Equal(["closed-after"], _judged);
    }

    [Fact]
    public async Task AProfileAddedLater_HasItsOpenConversationsScoredWhenTheyClose()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(30), isClosed: true);
        await SaveConversationAsync("other-open", _start.AddMinutes(1), isClosed: false, profileId: "profile-2");
        await SaveConversationAsync("other-closed", _start.AddMinutes(1), isClosed: true, profileId: "profile-2");
        await PassAsync(_start.AddMinutes(40));

        // Act
        _cohort.ProfileIds = [ProfileId, "profile-2"];
        await PassAsync(_start.AddMinutes(50));
        await CloseConversationAsync("other-open", _start.AddMinutes(55));
        await PassAsync(_start.AddMinutes(60));

        // Assert
        Assert.Equal(["a", "other-open"], _judged);
    }

    [Fact]
    public async Task AConversationWithoutACustomerTurn_IsPassed()
    {
        // Arrange
        await SaveConversationAsync("empty", _start.AddMinutes(1), isClosed: true);

        // Act
        await PassAsync(_start.AddMinutes(20));

        // Assert
        Assert.Empty(_judged);
        Assert.Empty(_cohort.Progress.Pending);
        Assert.Equal(_start.AddMinutes(1), _cohort.CursorUtc);
    }

    [Fact]
    public async Task TwoCohortsWithOneName_EachScoreTheirConversations()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await PassAsync(_start.AddMinutes(20));
        _cohort = new AIQACohort
        {
            ItemId = "cohort-2",
            Name = _cohort.Name,
            ProfileIds = [ProfileId],
            SamplePercent = 100,
            CheckKnowledge = false,
            CursorUtc = _start,
        };

        // Act
        await PassAsync(_start.AddMinutes(20));

        // Assert
        Assert.Equal(["a", "a"], _judged);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEditMadeDuringAPass_IsKept(bool isDeleted)
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await InStoreAsync(store => store.CreateAsync(_cohort));
        _now = _start.AddMinutes(20);
        _whileJudging = () => InStoreAsync(async store =>
        {
            var cohort = await store.FindByIdAsync(_cohort.ItemId);

            if (isDeleted)
            {
                await store.DeleteAsync(cohort);

                return;
            }

            cohort.Enabled = false;
            cohort.PassingScore = 95;
            await store.UpdateAsync(cohort);
        });

        // Act
        await RunTaskAsync();

        // Assert
        AIQACohort saved = null;
        await InStoreAsync(async store => saved = await store.FindByIdAsync(_cohort.ItemId));

        Assert.Equal(["a"], await ListScoredAsync());

        if (isDeleted)
        {
            Assert.Null(saved);

            return;
        }

        Assert.False(saved.Enabled);
        Assert.Equal(95, saved.PassingScore);
        Assert.Equal(_start.AddMinutes(1), saved.CursorUtc);
    }

    [Fact]
    public async Task AConflictWhileSavingTheProgress_CostsNoOtherCohortItsEvaluations()
    {
        // Arrange: two cohorts score the same conversation, and the first is changed while its progress is saved.
        await SaveTwoCohortsAsync();

        // Act
        await RunTaskAsync(beforeProgress: async scored =>
        {
            if (scored.ItemId == _cohort.ItemId)
            {
                await InStoreAsync(async store =>
                {
                    var cohort = await store.FindByIdAsync(_cohort.ItemId);
                    cohort.PassingScore = 95;
                    await store.UpdateAsync(cohort);
                });
            }
        });
        var scored = await ListScoredAsync();
        await RunTaskAsync();

        // Assert: the second run starts the first cohort where it was, and scores nothing twice.
        Assert.Equal(["a", "a"], scored);
        Assert.Equal(["a", "a"], _judged);
        Assert.Equal(["a", "a"], await ListScoredAsync());
        Assert.Equal(2, _events.Count);
    }

    [Fact]
    public async Task AWorkflowThatFailsToSave_CostsNoCohortItsEvaluationsOrProgress()
    {
        // Arrange: the failure is swallowed, as a workflow does, and leaves its session unable to store anything.
        await SaveTwoCohortsAsync();
        _onEvent = session => BreakAsync(session);

        // Act
        await RunTaskAsync();

        // Assert
        AIQACohort first = null;
        await InStoreAsync(async store => first = await store.FindByIdAsync(_cohort.ItemId));

        Assert.Equal(["a", "a"], await ListScoredAsync());
        Assert.Equal(2, _events.Count);
        Assert.Equal(_start.AddMinutes(1), first.CursorUtc);
    }

    [Fact]
    public async Task AnEvaluationThatCouldNotBeStored_EndsThePass_AndRaisesNoEvent()
    {
        // Arrange: storing the evaluation of the first conversation fails when the second one is read.
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await SaveConversationAsync("b", _start.AddMinutes(2), isClosed: true);
        await SaveConversationAsync("c", _start.AddMinutes(3), isClosed: true);
        await InStoreAsync(store => store.CreateAsync(_cohort));
        _now = _start.AddMinutes(20);
        _whileJudgingIn = session => session.SaveAsync(new UnsavableDocument(), false, null, TestContext.Current.CancellationToken);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunTaskAsync());

        // Assert
        Assert.Equal(["a"], _judged);
        Assert.Empty(await ListScoredAsync());
        Assert.Empty(_events);
    }

    [Fact]
    public async Task AFailureLaterInThePass_StillRaisesTheEventsOfWhatWasStored()
    {
        // Arrange: the evaluation of the second conversation can't be stored.
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await SaveConversationAsync("b", _start.AddMinutes(2), isClosed: true);
        await SaveConversationAsync("c", _start.AddMinutes(3), isClosed: true);
        await InStoreAsync(store => store.CreateAsync(_cohort));
        _now = _start.AddMinutes(20);
        _whileJudgingIn = session => _judged.Count == 1
            ? session.SaveAsync(new UnsavableDocument(), false, null, TestContext.Current.CancellationToken)
            : Task.CompletedTask;

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunTaskAsync());

        // Assert
        Assert.Equal(["a", "b"], _judged);
        Assert.Equal(["a"], await ListScoredAsync());
        Assert.Single(_events);
    }

    [Fact]
    public async Task AnEvaluation_IsCommittedBeforeTheNextConversationIsJudged()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await SaveConversationAsync("b", _start.AddMinutes(2), isClosed: true);
        await InStoreAsync(store => store.CreateAsync(_cohort));
        _now = _start.AddMinutes(20);
        var storedBefore = new List<string[]>();
        _whileJudging = async () => storedBefore.Add(await ListScoredAsync());

        // Act
        await RunTaskAsync();

        // Assert: another session sees it, so the pass holds no write open while the model answers.
        Assert.Equal([[], ["a"]], storedBefore);
        Assert.Equal(["a", "b"], await ListScoredAsync());
        Assert.Equal(2, _events.Count);
    }

    [Fact]
    public async Task ASiteThatStopsWhileTheProgressIsSaved_StillRaisesTheEvents()
    {
        // Arrange
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await InStoreAsync(store => store.CreateAsync(_cohort));
        _now = _start.AddMinutes(20);

        // Act
        await Record.ExceptionAsync(() => RunTaskAsync(beforeProgress: _ => throw new OperationCanceledException()));
        var events = _events.Count;
        await RunTaskAsync();

        // Assert: the next run skips the conversation, so it could not make up for a missed event.
        Assert.Equal(1, events);
        Assert.Single(_events);
        Assert.Equal(["a"], await ListScoredAsync());
    }

    private async Task SaveTwoCohortsAsync()
    {
        await SaveConversationAsync("a", _start.AddMinutes(1), isClosed: true);
        await InStoreAsync(store => store.CreateAsync(_cohort));
        await InStoreAsync(store => store.CreateAsync(new AIQACohort
        {
            ItemId = "cohort-2",
            Name = "Second",
            Enabled = true,
            ProfileIds = [ProfileId],
            SamplePercent = 100,
            CheckKnowledge = false,
            CursorUtc = _start,
        }));
        _now = _start.AddMinutes(20);
    }

    private static async Task BreakAsync(ISession session)
    {
        try
        {
            await session.SaveAsync(new UnsavableDocument(), false, null, TestContext.Current.CancellationToken);
            await session.FlushAsync(TestContext.Current.CancellationToken);
        }
        catch (InvalidOperationException)
        {
            // Swallowed, as a workflow does with the failure of an activity.
        }
    }

    // Runs the task in a shell scope, whose host makes the child scopes it works in, each with its own session.
    private async Task RunTaskAsync(Func<AIQACohort, Task> beforeProgress = null)
    {
        var shellHost = new Mock<IShellHost>();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(shellHost.Object)
            .AddScoped(_ => _store.CreateSession())
            .AddScoped(provider => CreateCohortStore(provider.GetRequiredService<ISession>(), beforeProgress))
            .AddScoped(provider => CreateEvaluator(provider.GetRequiredService<ISession>()))
            .AddScoped(provider => CreateWorkflowManager(provider.GetRequiredService<ISession>()))
            .BuildServiceProvider();
        var shellContext = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = services, IsActivated = true };
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shellContext));

        await new ShellScope(shellContext).UsingAsync(scope => new AIQACohortJob().RunAsync(scope.ServiceProvider, TestContext.Current.CancellationToken));
    }

    private IAIQACohortStore CreateCohortStore(ISession session, Func<AIQACohort, Task> beforeProgress)
    {
        var inner = new AIQACohortStore(session, Options.Create(_options));
        var store = new Mock<IAIQACohortStore>();
        store.Setup(x => x.ListEnabledAsync(It.IsAny<CancellationToken>())).Returns((CancellationToken token) => inner.ListEnabledAsync(token));
        store.Setup(x => x.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns((string id, CancellationToken token) => inner.FindByIdAsync(id, token));
        store.Setup(x => x.SaveProgressAsync(It.IsAny<AIQACohort>(), It.IsAny<CancellationToken>())).Returns(async (AIQACohort cohort, CancellationToken token) =>
        {
            if (beforeProgress is not null)
            {
                await beforeProgress(cohort);
            }

            await inner.SaveProgressAsync(cohort, token);
        });

        return store.Object;
    }

    private IWorkflowManager CreateWorkflowManager(ISession session)
    {
        var manager = new Mock<IWorkflowManager>();
        manager
            .Setup(x => x.TriggerEventAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(async (string name, IDictionary<string, object> _, string _, bool _, bool _) =>
            {
                _events.Add(name);

                if (_onEvent is not null)
                {
                    await _onEvent(session);
                }

                return [];
            });

        return manager.Object;
    }

    private async Task InStoreAsync(Func<IAIQACohortStore, ValueTask> action)
    {
        await using var session = _store.CreateSession();

        await action(new AIQACohortStore(session, Options.Create(_options)));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task PassAsync(DateTime utcNow)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _now = utcNow;

        await using var session = _store.CreateSession();

        await CreateEvaluator(session).EvaluateNextAsync(_cohort, [], cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        // The cohort is stored between two passes, with its times cut to whole seconds.
        _cohort = JsonSerializer.Deserialize<AIQACohort>(JsonSerializer.Serialize(_cohort, JOptions.Default), JOptions.Default);
    }

    private AIQACohortEvaluator CreateEvaluator(ISession session)
    {
        var options = Options.Create(_options);

        var clock = new Mock<IClock>();
        clock.SetupGet(c => c.UtcNow).Returns(() => _now);

        var promptStore = new Mock<IAIChatSessionPromptStore>();
        promptStore
            .Setup(store => store.GetPromptsAsync(It.IsAny<string>()))
            .Returns(async (string sessionId) =>
            {
                // The real store runs a query here, which first stores what the session holds.
                await session.QueryIndex<AIChatSessionIndex>(_options.AICollectionName).CountAsync(TestContext.Current.CancellationToken);

                return
                [
                    new AIChatSessionPrompt
                    {
                        SessionId = sessionId,
                        Role = sessionId == "empty" ? ChatRole.Assistant : ChatRole.User,
                        Content = sessionId,
                        CreatedUtc = _start,
                    },
                ];
            });

        // Each conversation says its own identifier, so the judge knows which one it reads.
        var judge = new Mock<IAIConversationEvaluator>();
        judge
            .Setup(evaluator => evaluator.EvaluateAsync(It.IsAny<AIConversationEvaluationRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (AIConversationEvaluationRequest request, CancellationToken _) =>
            {
                if (_whileJudging is not null)
                {
                    await _whileJudging();
                }

                if (_whileJudgingIn is not null)
                {
                    await _whileJudgingIn(session);
                }

                return Judge(request.Turns[0].Text);
            });

        var profileManager = new Mock<IAIProfileManager>().Object;

        var evaluationService = new AIConversationEvaluationService(
            judge.Object,
            new YesSqlAIConversationEvaluationStore(session, options),
            Mock.Of<IAIChatSessionManager>(),
            promptStore.Object,
            profileManager,
            Mock.Of<IAICompletionContextBuilder>(),
            NullLogger<AIConversationEvaluationService>.Instance);

        return new AIQACohortEvaluator(
            session,
            options,
            promptStore.Object,
            profileManager,
            evaluationService,
            knowledgeCollector: null,
            clock.Object,
            NullLogger<AIQACohortEvaluator>.Instance);
    }

    private AIConversationEvaluation Judge(string sessionId)
    {
        _judged.Add(sessionId);

        if (_failing.Contains(sessionId))
        {
            throw new InvalidOperationException("The judge failed.");
        }

        return _hasJudge
            ? new AIConversationEvaluation { Score = 90, PassingScore = 70, Passed = true, EvaluatedUtc = _now }
            : null;
    }

    private async Task SaveConversationAsync(
        string sessionId,
        DateTime lastActivityUtc,
        bool isClosed,
        DateTime? closedUtc = null,
        string profileId = ProfileId)
    {
        await using var session = _store.CreateSession();

        await session.SaveAsync(new AIChatSession
        {
            SessionId = sessionId,
            ProfileId = profileId,
            Status = isClosed ? ChatSessionStatus.Closed : ChatSessionStatus.Active,
            CreatedUtc = lastActivityUtc,
            LastActivityUtc = lastActivityUtc,
            ClosedAtUtc = isClosed ? closedUtc ?? lastActivityUtc : null,
        }, false, _options.AICollectionName, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task CloseConversationAsync(string sessionId, DateTime closedUtc, DateTime? lastActivityUtc = null)
    {
        await using var session = _store.CreateSession();

        var chatSession = await session
            .Query<AIChatSession, AIChatSessionIndex>(index => index.SessionId == sessionId, _options.AICollectionName)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        chatSession.Status = ChatSessionStatus.Closed;
        chatSession.ClosedAtUtc = closedUtc;
        chatSession.LastActivityUtc = lastActivityUtc ?? chatSession.LastActivityUtc;

        await session.SaveAsync(chatSession, false, _options.AICollectionName, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SaveEvaluationAsync(string sessionId, string label)
    {
        await using var session = _store.CreateSession();

        await session.SaveAsync(new AIConversationEvaluation
        {
            ItemId = "evaluation-1",
            SessionId = sessionId,
            ProfileId = ProfileId,
            Label = label,
            EvaluatedUtc = _start,
        }, false, _options.AICollectionName, TestContext.Current.CancellationToken);

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string[]> ListScoredAsync()
    {
        await using var session = _store.CreateSession();

        var rows = await session
            .QueryIndex<AIConversationEvaluationIndex>(_options.AICollectionName)
            .ListAsync(TestContext.Current.CancellationToken);

        return [.. rows.Select(row => row.SessionId).Order(StringComparer.Ordinal)];
    }

    private sealed class UnsavableDocument
    {
        private readonly string _reason = "This document can't be written.";

        public string Value => throw new InvalidOperationException(_reason);
    }
}
