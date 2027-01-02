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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.KnowledgeBase;

/// <summary>
/// The Knowledge Base Lifecycle: publishing in a governed category waits for approval, and an internal article is never
/// suggested to a visitor.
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
    public async Task GovernedPublish_AnnouncedForAnArticleAlreadySavedAsPublished_MakesItADraft()
    {
        // Arrange: creating an item published saves it so before announcing the publish.
        var article = Article("governed");
        article.Published = true;
        var handler = Handler(new RecordingGateway(), new KnowledgeArticlePublishGate(), governedIds: ["governed"]);
        var context = new PublishContentContext(article, null);

        // Act
        await handler.PublishingAsync(context);

        // Assert
        Assert.False(article.Published);
        Assert.True(context.Cancel);
    }

    [Fact]
    public async Task GovernedPublish_OfAnImport_IsLetThroughOnlyWhileItImports()
    {
        // Arrange
        var gateway = new RecordingGateway();
        var handler = Handler(gateway, new KnowledgeArticlePublishGate(), governedIds: ["governed"]);
        var article = Article("governed");
        var imported = new PublishContentContext(article, null);
        var later = new PublishContentContext(Article("governed"), null);

        // Act
        await handler.ImportingAsync(new ImportContentContext(article));
        await handler.PublishingAsync(imported);
        await handler.ImportedAsync(new ImportContentContext(article));
        await handler.PublishingAsync(later);

        // Assert: the imported one publishes; publishing the article afterwards is held.
        Assert.False(imported.Cancel);
        Assert.Equal(KnowledgeArticleState.Published, article.GetOrCreate<KnowledgeArticleLifecyclePart>().State);
        Assert.True(later.Cancel);
        Assert.Equal(["governed"], gateway.Asked);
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

        return new KnowledgeArticleLifecycleHandler(
            governance.Object,
            gate,
            new Lazy<IContentManager>(services.GetRequiredService<IContentManager>),
            new Lazy<IEnumerable<IKnowledgeArticleLifecycleObserver>>(services.GetRequiredService<IEnumerable<IKnowledgeArticleLifecycleObserver>>),
            NullLogger<KnowledgeArticleLifecycleHandler>.Instance,
            new Mock<Microsoft.AspNetCore.Mvc.Localization.IHtmlLocalizer<KnowledgeArticleLifecycleHandler>>().Object,
            approvals: new Lazy<IKnowledgeArticleApprovalGateway>(services.GetService<IKnowledgeArticleApprovalGateway>),
            notifier: services.GetService<INotifier>());
    }

    private static ContentItem Article(string id)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = KnowledgeBaseConstants.ArticleType,
            DisplayText = id,
            Latest = true,
        };
        item.Apply(new KnowledgeArticlePart { Summary = id });
        item.Apply(new KnowledgeArticleLifecyclePart { OwnerId = "owner" });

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

    private sealed class RecordingGateway : IKnowledgeArticleApprovalGateway
    {
        public List<string> Asked { get; } = [];

        public Task<IReadOnlyList<string>> RequestAsync(ContentItem article, CancellationToken cancellationToken = default)
        {
            Asked.Add(article.ContentItemId);

            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }
}
