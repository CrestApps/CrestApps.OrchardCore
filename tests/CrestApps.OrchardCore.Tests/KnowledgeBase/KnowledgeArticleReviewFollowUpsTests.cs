using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.KnowledgeBase;

/// <summary>
/// The review follow-up of an article: scheduled for its owner when a published article gets a review date, whoever saves
/// it, canceled when it is no longer due, and one notice to the owner on the day.
/// </summary>
public sealed class KnowledgeArticleReviewFollowUpsTests
{
    private const string ArticleId = "article";

    private static readonly DateOnly _today = DateOnly.FromDateTime(CalendarTestHarness.Now);

    private readonly RecordingFollowUpService _followUps = new();
    private readonly RecordingFollowUpNoticeSender _notices = new();
    private readonly RecordingObserver _observer = new();
    private readonly Mock<IContentManager> _contents = new();

    [Fact]
    public async Task Published_SchedulesForTheOwnerOnTheReviewDate()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        await PublishedAsync(harness, Article(reviewDate: new DateOnly(2027, 6, 30)));

        // Assert: midnight of the review date in the site's time zone (New York).
        var followUp = Assert.Single(_followUps.FollowUps);
        Assert.Equal(KnowledgeLifecycleConstants.ReviewFollowUpKind, followUp.Kind);
        Assert.Equal(new RecordRef(RecordKinds.ContentItem, ArticleId), followUp.Subject);
        Assert.Equal(new PartyRef(PartyKinds.User, "owner"), followUp.Recipient);
        Assert.Equal(new DateTime(2027, 6, 30, 4, 0, 0, DateTimeKind.Utc), followUp.AnchorUtc);
    }

    [Fact]
    public async Task SavedAgain_SchedulesOnlyForAnotherDateOrOwner()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await PublishedAsync(harness, Article(reviewDate: _today.AddDays(30)));

        // Act
        await PublishedAsync(harness, Article(reviewDate: _today.AddDays(30)));
        var afterSameDate = _followUps.FollowUps.Count;
        await PublishedAsync(harness, Article(reviewDate: _today.AddDays(60)));
        var afterNewDate = _followUps.FollowUps.Count;
        await PublishedAsync(harness, Article(reviewDate: _today.AddDays(60), ownerId: "next-owner"));

        // Assert
        Assert.Equal(1, afterSameDate);
        Assert.Equal(2, afterNewDate);
        Assert.Equal(3, _followUps.FollowUps.Count);
        Assert.Equal("next-owner", Assert.Single(_followUps.Open).Recipient.Id);
    }

    [Theory]
    [InlineData(KnowledgeArticleState.Published, true)]
    [InlineData(KnowledgeArticleState.Published, false)]
    [InlineData(KnowledgeArticleState.Retired, true)]
    [InlineData(KnowledgeArticleState.Draft, true)]
    public async Task NoLongerDue_CancelsFollowUp(KnowledgeArticleState state, bool withDate)
    {
        // Arrange: the date is cleared, moved to the past, or the article is retired or unpublished.
        await using var harness = await CreateAsync();
        await PublishedAsync(harness, Article(reviewDate: _today.AddDays(30)));
        DateOnly? reviewDate = !withDate ? null : state == KnowledgeArticleState.Published ? _today.AddDays(-1) : _today.AddDays(30);

        // Act
        await PublishedAsync(harness, Article(state, reviewDate));

        // Assert
        Assert.Equal(FollowUpState.Canceled, Assert.Single(_followUps.FollowUps).State);
    }

    [Fact]
    public async Task ReminderSentOrCanceledByAPerson_IsNotScheduledAgain()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await PublishedAsync(harness, Article(reviewDate: _today));
        var followUp = _followUps.FollowUps[0];

        // Act
        followUp.State = FollowUpState.Completed;
        await PublishedAsync(harness, Article(reviewDate: _today));
        followUp.State = FollowUpState.Canceled;
        followUp.StateChangedBy = "editor-id";
        await PublishedAsync(harness, Article(reviewDate: _today));

        // Assert
        Assert.Single(_followUps.FollowUps);
    }

    [Fact]
    public async Task DraftOrPastDate_SchedulesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        await PublishedAsync(harness, Article(KnowledgeArticleState.Draft, _today.AddDays(30)));
        await PublishedAsync(harness, Article(reviewDate: _today.AddDays(-1)));

        // Assert
        Assert.Empty(_followUps.FollowUps);
    }

    [Fact]
    public async Task DraftDiscarded_FollowsThePublishedVersion()
    {
        // Arrange: a draft over the published article moved the date.
        await using var harness = await CreateAsync();
        var published = Article(reviewDate: _today.AddDays(30));
        var draft = Article(reviewDate: _today.AddDays(60));
        await PublishedAsync(harness, draft);
        _contents.Setup(manager => manager.GetAsync(ArticleId, VersionOptions.Published)).ReturnsAsync(published);

        // Act
        await harness.RunAsync(services => services.GetRequiredService<KnowledgeArticleReviewFollowUpTrigger>().RemovedAsync(new RemoveContentContext(draft)));

        // Assert
        Assert.True(KnowledgeArticleReviewScheduler.IsAbout(Assert.Single(_followUps.Open), _today.AddDays(30)));
    }

    [Fact]
    public async Task ArticlesFromBefore_GetTheirFollowUpsOnce()
    {
        // Arrange: articles saved while Follow-ups was off.
        await using var harness = await CreateAsync();
        ContentItem[] articles =
        [
            Article(reviewDate: _today.AddDays(30), id: "due-later"),
            Article(reviewDate: _today.AddDays(-30), id: "past"),
            Article(KnowledgeArticleState.Draft, _today.AddDays(30), id: "draft"),
            Article(id: "undated"),
        ];
        await harness.RunAsync(async services =>
        {
            foreach (var article in articles)
            {
                await services.GetRequiredService<ISession>().SaveAsync(article, cancellationToken: TestContext.Current.CancellationToken);
            }
        });
        _contents.Setup(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.Latest))
            .ReturnsAsync((string id, VersionOptions _) => articles.Single(article => article.ContentItemId == id));

        // Act
        var done = await RunStepAsync(harness);
        await RunStepAsync(harness);

        // Assert
        Assert.True(done);
        Assert.Equal("due-later", Assert.Single(_followUps.FollowUps).Subject.Id);
    }

    [Fact]
    public async Task Step_RemindsTheOwnerOnce()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var article = Article(reviewDate: _today);
        await PublishedAsync(harness, article);
        _contents.Setup(manager => manager.GetAsync(ArticleId, VersionOptions.Latest)).ReturnsAsync(article);

        // Act
        var result = await SendAsync(harness);

        // Assert
        Assert.Equal(FollowUpStepOutcome.Sent, result.Outcome);
        Assert.Equal("owner", Assert.Single(_notices.Sent).FollowUp.Recipient.Id);
        Assert.Equal([ArticleId], _observer.Due);
    }

    [Fact]
    public async Task Step_OwnerNotReached_StillRaisesReviewDue()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var article = Article(reviewDate: _today);
        await PublishedAsync(harness, article);
        _contents.Setup(manager => manager.GetAsync(ArticleId, VersionOptions.Latest)).ReturnsAsync(article);
        _notices.Unreachable.Add("owner");

        // Act
        var result = await SendAsync(harness);

        // Assert
        Assert.Equal(FollowUpStepOutcome.Skipped, result.Outcome);
        Assert.Equal([ArticleId], _observer.Due);
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("retired")]
    [InlineData("date")]
    [InlineData("owner")]
    public async Task Step_StopsWhenTheArticleChanged(string change)
    {
        // Arrange: the article changed without the follow-up hearing about it.
        await using var harness = await CreateAsync();
        await PublishedAsync(harness, Article(reviewDate: _today));
        var current = change switch
        {
            "deleted" => null,
            "retired" => Article(KnowledgeArticleState.Retired, _today),
            "date" => Article(reviewDate: _today.AddDays(30)),
            _ => Article(reviewDate: _today, ownerId: "next-owner"),
        };
        _contents.Setup(manager => manager.GetAsync(ArticleId, VersionOptions.Latest)).ReturnsAsync(current);

        // Act
        var result = await SendAsync(harness);

        // Assert
        Assert.Equal(FollowUpStepOutcome.Stop, result.Outcome);
        Assert.Empty(_notices.Sent);
        Assert.Empty(_observer.Due);
    }

    private Task<CalendarTestHarness> CreateAsync()
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddSingleton<IClock>(new ZonedTestClock(CalendarTestHarness.Now));
                services.AddSingleton(_contents.Object);
                services.AddSingleton<IFollowUpService>(_followUps);
                services.AddSingleton<IFollowUpNoticeSender>(_notices);
                services.AddSingleton<IKnowledgeArticleLifecycleObserver>(_observer);
                services.AddScoped<SiteCalendar>();
                services.AddScoped<KnowledgeArticleReviewScheduler>();
                services.AddLazy<KnowledgeArticleReviewScheduler>();
                services.AddLazy<IContentManager>();
                services.AddScoped<KnowledgeArticleReviewFollowUpTrigger>();
                services.AddScoped<KnowledgeArticleReviewFollowUpHandler>();
                services.AddScoped<KnowledgeArticleReviewFollowUpsStep>();
            },
            KnowledgeArticleLifecycleIndex.CreateTableAsync,
            [new KnowledgeArticleLifecycleIndexProvider()]);

    private static Task PublishedAsync(CalendarTestHarness harness, ContentItem article)
        => harness.RunAsync(services => services.GetRequiredService<KnowledgeArticleReviewFollowUpTrigger>().PublishedAsync(new PublishContentContext(article, null)));

    private static Task<bool> RunStepAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<KnowledgeArticleReviewFollowUpsStep>().RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken));

    private Task<FollowUpStepResult> SendAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<KnowledgeArticleReviewFollowUpHandler>().SendAsync(new FollowUpStepContext { FollowUp = _followUps.FollowUps[0] }, TestContext.Current.CancellationToken), commit: false);

    private static ContentItem Article(KnowledgeArticleState state = KnowledgeArticleState.Published, DateOnly? reviewDate = null, string ownerId = "owner", string id = ArticleId)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = KnowledgeBaseConstants.ArticleType,
            DisplayText = id,
            Latest = true,
            Published = state == KnowledgeArticleState.Published,
        };
        item.Apply(new KnowledgeArticlePart { Summary = id });
        item.Apply(new KnowledgeArticleLifecyclePart { OwnerId = ownerId, State = state, ReviewDate = reviewDate });

        return item;
    }

    private sealed class RecordingObserver : IKnowledgeArticleLifecycleObserver
    {
        public List<string> Due { get; } = [];

        public Task ReviewDueAsync(ContentItem article, CancellationToken cancellationToken = default)
        {
            Due.Add(article.ContentItemId);

            return Task.CompletedTask;
        }
    }
}
