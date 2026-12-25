using System.Security.Claims;
using CrestApps.OrchardCore.ContentAccessControl.Indexes;
using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Indexes;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.KnowledgeBase.Services;
using CrestApps.OrchardCore.Roles.Core.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.ContentAccessControl;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Modules;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.KnowledgeBase;

/// <summary>
/// The Knowledge Base Lifecycle (WP04-T06): publishing in a governed category waits for approval, the review reminder is
/// sent once per review date, and an internal article is never suggested to a visitor.
/// </summary>
public sealed class KnowledgeLifecycleTests
{
    [Fact]
    public async Task GovernedPublish_NeedsApproval()
    {
        // Arrange
        var gateway = new RecordingGateway();
        var gate = new KnowledgeArticlePublishGate();
        var governed = Article("governed");
        var open = Article("open");
        var approved = Article("approved");
        gate.Approve("approved");
        var handler = Handler(gateway, gate, governedIds: ["governed", "approved"]);

        // Act
        var governedContext = new PublishContentContext(governed, null);
        var openContext = new PublishContentContext(open, null);
        var approvedContext = new PublishContentContext(approved, null);
        await handler.PublishingAsync(governedContext);
        await handler.PublishingAsync(openContext);
        await handler.PublishingAsync(approvedContext);

        // Assert: the governed article is held in review with a request asked; the others publish.
        Assert.True(governedContext.Cancel);
        Assert.Equal(KnowledgeArticleState.InReview, governed.GetOrCreate<KnowledgeArticleLifecyclePart>().State);
        Assert.Equal(["governed"], gateway.Asked);
        Assert.False(openContext.Cancel);
        Assert.Equal(KnowledgeArticleState.Published, open.GetOrCreate<KnowledgeArticleLifecyclePart>().State);
        Assert.False(approvedContext.Cancel);
        Assert.Equal(KnowledgeArticleState.Published, approved.GetOrCreate<KnowledgeArticleLifecyclePart>().State);
    }

    [Fact]
    public async Task ReviewReminder_Once()
    {
        // Arrange: a published article due for review yesterday, one due tomorrow, and a draft due yesterday.
        var notifier = new RecordingNotifier();
        await using var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddScoped(provider => ContentManagerOver(provider.GetRequiredService<ISession>()));
                services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => CalendarTestHarness.Now, TimeSpan.Zero));
                services.AddSingleton<IKnowledgeArticleReviewNotifier>(notifier);
                services.AddScoped<KnowledgeArticleReviewReminders>();
            },
            KnowledgeArticleLifecycleIndex.CreateTableAsync,
            [new KnowledgeArticleLifecycleIndexProvider()]);
        var today = DateOnly.FromDateTime(CalendarTestHarness.Now);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(Article("due", KnowledgeArticleState.Published, today.AddDays(-1)));
            await session.SaveAsync(Article("later", KnowledgeArticleState.Published, today.AddDays(1)));
            await session.SaveAsync(Article("draft", KnowledgeArticleState.Draft, today.AddDays(-1)));

            return true;
        });

        // Act
        var first = await harness.RunAsync(services => services.GetRequiredService<KnowledgeArticleReviewReminders>().SendDueAsync(TestContext.Current.CancellationToken));
        var second = await harness.RunAsync(services => services.GetRequiredService<KnowledgeArticleReviewReminders>().SendDueAsync(TestContext.Current.CancellationToken));

        // Assert: one reminder, to the owner, for the published article due; none the second time.
        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal([("due", "owner")], notifier.Sent);
    }

    [Fact]
    public async Task InternalArticle_NotInSuggestApiForAnonymous()
    {
        // Arrange: a public article and an internal one (staff roles) about the same thing.
        await using var harness = await CalendarTestHarness.CreateAsync(
            services => services.AddScoped<KnowledgeArticleSearch>(),
            async schema =>
            {
                await schema.CreateMapIndexTableAsync<KnowledgeArticleIndex>(table => table
                    .Column<string>("ContentItemId", column => column.WithLength(26))
                    .Column<string>("Title", column => column.WithLength(255))
                    .Column<string>("Summary", column => column.WithLength(1000))
                    .Column<string>("CategoryId", column => column.Nullable().WithLength(26))
                    .Column<DateTime>("PublishedUtc", column => column.Nullable())
                    .Column<int>("HelpfulCount", column => column.Nullable()));
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
            },
            [new KnowledgeArticleIndexProvider(), new ContentAccessRoleIndexProvider(ContentAccessRoleIndexTests.DefinitionServices(KnowledgeBaseConstants.ArticleType))]);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(Readable("public", "Reset your VPN password", []));
            await session.SaveAsync(Readable("internal", "Reset a VPN password for a customer", ["Editor", "Administrator"]));

            return true;
        });

        // Act: the suggestions a visitor gets from help/api/suggest (their own roles and the visitor reader).
        var suggested = await harness.RunAsync(
            async services => (await services.GetRequiredService<KnowledgeArticleSearch>().SuggestAsync(new ClaimsPrincipal(new ClaimsIdentity()), "VPN password", 5, KnowledgeArticleSearch.VisitorReader, TestContext.Current.CancellationToken)).Select(article => article.ContentItemId).ToList(),
            commit: false);

        // Assert
        Assert.Equal(["public"], suggested);
    }

    private static KnowledgeArticleLifecycleHandler Handler(IKnowledgeArticleApprovalGateway gateway, KnowledgeArticlePublishGate gate, IReadOnlyCollection<string> governedIds)
    {
        var contentManager = new Mock<IContentManager>();
        var services = new ServiceCollection()
            .AddSingleton(gateway)
            .AddSingleton(contentManager.Object)
            .BuildServiceProvider();
        var governance = new Mock<KnowledgeArticleGovernance>(services);
        governance.Setup(value => value.IsGovernedAsync(It.IsAny<ContentItem>())).ReturnsAsync((ContentItem item) => governedIds.Contains(item.ContentItemId));

        return new KnowledgeArticleLifecycleHandler(governance.Object, gate, services, NullLogger<KnowledgeArticleLifecycleHandler>.Instance, new Mock<Microsoft.AspNetCore.Mvc.Localization.IHtmlLocalizer<KnowledgeArticleLifecycleHandler>>().Object);
    }

    private static ContentItem Article(string id, KnowledgeArticleState state = KnowledgeArticleState.Draft, DateOnly? reviewDate = null)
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
        item.Apply(new KnowledgeArticleLifecyclePart { OwnerId = "owner", State = state, ReviewDate = reviewDate });

        return item;
    }

    private static ContentItem Readable(string id, string title, string[] roles)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = KnowledgeBaseConstants.ArticleType,
            DisplayText = title,
            Published = true,
            Latest = true,
            PublishedUtc = CalendarTestHarness.Now,
        };
        item.Apply(new KnowledgeArticlePart { Summary = title });
        item.Weld(new RolePickerPart { RoleNames = roles });

        return item;
    }

    private static IContentManager ContentManagerOver(ISession session)
    {
        var contents = new Mock<IContentManager>();
        contents.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .Returns(async (string id, VersionOptions _) => await session.Query<ContentItem, KnowledgeArticleLifecycleIndex>(index => index.ContentItemId == id).FirstOrDefaultAsync());
        contents.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>()))
            .Returns(async (ContentItem item) => await session.SaveAsync(item));

        return contents.Object;
    }

    private sealed class RecordingGateway : IKnowledgeArticleApprovalGateway
    {
        public List<string> Asked { get; } = [];

        public Task<IReadOnlyList<string>> RequestAsync(ContentItem article, CancellationToken cancellationToken = default)
        {
            Asked.Add(article.ContentItemId);

            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }

    private sealed class RecordingNotifier : IKnowledgeArticleReviewNotifier
    {
        public List<(string ArticleId, string OwnerId)> Sent { get; } = [];

        public Task NotifyAsync(ContentItem article, string ownerId, CancellationToken cancellationToken = default)
        {
            Sent.Add((article.ContentItemId, ownerId));

            return Task.CompletedTask;
        }
    }
}
