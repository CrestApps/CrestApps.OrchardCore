using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.Tests.Approvals;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Tests.KnowledgeBase;

/// <summary>
/// Approving an article of a governed category publishes the text the approvers were asked about, and no other: a
/// decision is refused once the article changed (S-04 of the professional services review). The requests run through the real approval
/// service; the articles are read back from their JSON between two requests, as they are from the database.
/// </summary>
public sealed class KnowledgeArticleApprovalTests
{
    private const string ArticleId = "article-1";

    [Fact]
    public async Task Approve_AnArticleEditedAfterTheRequest_PublishesNothing()
    {
        // Arrange: the draft is edited in place, so its version id stays the same.
        var site = new Site();
        await site.PublishAsync();
        var asked = await site.PendingAsync();
        var versionId = (await site.LatestAsync()).ContentItemVersionId;
        await site.EditAsync(article => article.Alter<KnowledgeArticlePart>(part => part.Summary = "Nobody reviewed this."));

        // Act
        var result = await site.DecideAsync(asked, ApprovalDecisionKind.Approve);

        // Assert
        Assert.Equal(versionId, (await site.LatestAsync()).ContentItemVersionId);
        Assert.False(result.Succeeded);
        Assert.Contains("changed", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Contains("publish it again", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Empty(site.Published);
        Assert.Equal(ApprovalStatus.Pending, asked.Status);
    }

    [Fact]
    public async Task Reject_AnArticleEditedAfterTheRequest_IsRefused()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();
        var asked = await site.PendingAsync();
        await site.EditAsync(article => article.Alter<TitlePart>(part => part.Title = "Another title"));

        // Act
        var result = await site.DecideAsync(asked, ApprovalDecisionKind.Reject);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(ApprovalStatus.Pending, asked.Status);
    }

    [Fact]
    public async Task Approve_AnArticleNobodyEdited_PublishesTheReviewedText()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();

        // Act
        var result = await site.DecideAsync(await site.PendingAsync(), ApprovalDecisionKind.Approve);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(["The reviewed text."], site.Published);
        Assert.Equal(KnowledgeArticleState.Published, await site.StateAsync());
    }

    [Fact]
    public async Task Approve_AfterTheSaveOfTheRequestFilledInAValue_PublishesTheArticle()
    {
        // Arrange: a handler of another module completes the article when it is saved, as Autoroute does with a path.
        var site = new Site
        {
            OnUpdated = article => ((JsonObject)article.Content)["AutoroutePart"] = new JsonObject { ["Path"] = "help/reset-a-password" },
        };
        await site.PublishAsync();

        // Act
        var result = await site.DecideAsync(await site.PendingAsync(), ApprovalDecisionKind.Approve);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Single(site.Published);
    }

    [Fact]
    public async Task Publish_AnEditedArticleAgain_ReplacesTheRequestAndPublishesTheNewText()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();
        var first = await site.PendingAsync();
        await site.EditAsync(article => article.Alter<KnowledgeArticlePart>(part => part.Summary = "The new text."));

        // Act
        await site.PublishAsync();
        var second = await site.PendingAsync();
        var stateWhileAsked = await site.StateAsync();
        var result = await site.DecideAsync(second, ApprovalDecisionKind.Approve);

        // Assert
        Assert.Equal(ApprovalStatus.Canceled, first.Status);
        Assert.NotEqual(first.ItemId, second.ItemId);
        Assert.Equal(KnowledgeArticleState.InReview, stateWhileAsked);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(["The new text."], site.Published);
    }

    [Fact]
    public async Task Publish_AnArticleNobodyEditedAgain_KeepsTheRequest()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();
        var first = await site.PendingAsync();

        // Act
        await site.PublishAsync();

        // Assert
        Assert.Same(first, await site.PendingAsync());
        Assert.Equal(KnowledgeArticleState.InReview, await site.StateAsync());
    }

    [Fact]
    public async Task Publish_WhenApprovalCannotBeAsked_LeavesTheArticleADraft()
    {
        // Arrange
        var site = new Site();
        site.Approvals.Policies.Clear();

        // Act
        await site.PublishAsync();

        // Assert
        Assert.Equal(KnowledgeArticleState.Draft, await site.StateAsync());
        Assert.Empty(site.Published);
    }

    [Fact]
    public async Task Approve_ARequestMadeWithoutAVersion_PublishesTheArticle()
    {
        // Arrange: the workflow Request approval task names the record only.
        var site = new Site();
        await site.AskAsWorkflowAsync();

        // Act
        var result = await site.DecideAsync(await site.PendingAsync(), ApprovalDecisionKind.Approve);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(["The reviewed text."], site.Published);
    }

    [Fact]
    public async Task Request_WithoutAVersionAboutAnArticleNobodyEdited_KeepsTheRequest()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();
        var first = await site.PendingAsync();

        // Act
        await site.AskAsWorkflowAsync();

        // Assert
        Assert.Same(first, await site.PendingAsync());
        Assert.Equal(ApprovalStatus.Pending, first.Status);
    }

    [Fact]
    public async Task Request_WithoutAVersionAboutAnEditedArticle_AsksAboutTheNewText()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();
        var first = await site.PendingAsync();
        await site.EditAsync(article => article.Alter<KnowledgeArticlePart>(part => part.Summary = "The new text."));

        // Act
        await site.AskAsWorkflowAsync();
        var second = await site.PendingAsync();
        var result = await site.DecideAsync(second, ApprovalDecisionKind.Approve);

        // Assert
        Assert.Equal(ApprovalStatus.Canceled, first.Status);
        Assert.NotEqual(first.ItemId, second.ItemId);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(["The new text."], site.Published);
    }

    [Fact]
    public async Task Publish_AfterTheCategoryStoppedBeingGoverned_WithdrawsThePendingRequest()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();
        var asked = await site.PendingAsync();
        site.Governed = false;

        // Act
        await site.PublishAsync();

        // Assert
        Assert.Equal(["The reviewed text."], site.Published);
        Assert.Equal(ApprovalStatus.Canceled, asked.Status);
        Assert.Null(await site.PendingAsync());
        Assert.Equal(KnowledgeArticleState.Published, await site.StateAsync());
    }

    [Fact]
    public async Task Publish_ThatDidNotGoThrough_KeepsThePendingRequest()
    {
        // Arrange: the publish fails after its handlers ran, so the article stays a draft.
        var site = new Site();
        await site.PublishAsync();
        var asked = await site.PendingAsync();
        site.Governed = false;
        site.PublishRolledBack = true;

        // Act
        await site.PublishAsync();

        // Assert
        Assert.Equal(ApprovalStatus.Pending, asked.Status);
    }

    [Fact]
    public async Task Request_WithoutAVersion_IsAboutTheOwnerToo()
    {
        // Arrange: the owner doesn't decide their own article, however approval was asked.
        var site = new Site();

        // Act
        await site.AskAsWorkflowAsync();

        // Assert
        Assert.Equal(["owner"], (await site.PendingAsync()).SubjectUserIds);
    }

    [Fact]
    public async Task Publish_KeepsARequestMadeBecauseOfIt()
    {
        // Arrange: a workflow asks for a review of what was just published.
        var site = new Site { Governed = false };
        site.DuringPublish = site.AskAsync;

        // Act
        await site.PublishAsync();

        // Assert
        Assert.Equal(ApprovalStatus.Pending, (await site.PendingAsync()).Status);
    }

    [Fact]
    public async Task Publish_ThatGoesOnAlthoughHeld_KeepsThePendingRequest()
    {
        // Arrange: an import runs the publish handlers and publishes whatever they say.
        var site = new Site { IgnoresCancel = true };

        // Act
        await site.PublishAsync();

        // Assert
        Assert.Equal(ApprovalStatus.Pending, (await site.PendingAsync()).Status);
    }

    [Fact]
    public async Task GetSubjectUrl_OpensTheArticleFromAnyPage()
    {
        // Arrange
        var site = new Site();
        await site.PublishAsync();

        // Act
        var url = await site.Handler.GetSubjectUrlAsync(await site.PendingAsync(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal($"~/Admin/Contents/ContentItems/{ArticleId}/Edit", url);
    }

    /// <summary>
    /// One article of a governed category, with its approvals. Each public call is a request of its own.
    /// </summary>
    private sealed class Site
    {
        private readonly ServiceProvider _services;
        private readonly ShellContext _shell;
        private ContentItem _published;
        private string _stored;
        private ContentItem _loaded;

        public Site()
        {
            Approvals = new ApprovalsTestContext();
            Approvals.Policy(name: "KnowledgeArticles");
            Mock.Get(Approvals.PolicyManager).Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. Approvals.Policies]);

            var contents = new Mock<IContentManager>();
            contents.Setup(manager => manager.GetAsync(ArticleId, It.IsAny<VersionOptions>()))
                .ReturnsAsync((string _, VersionOptions options) => options.IsPublished ? _published : Load());
            contents.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Returns((ContentItem article) =>
            {
                OnUpdated?.Invoke(article);

                return Task.CompletedTask;
            });
            contents.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).Returns(async (ContentItem article) =>
            {
                var context = new PublishContentContext(article, null);
                await _services.GetRequiredService<KnowledgeArticleLifecycleHandler>().PublishingAsync(context);

                if (context.Cancel && !IgnoresCancel)
                {
                    return false;
                }

                if (DuringPublish is not null)
                {
                    await DuringPublish();
                }

                article.Published = true;
                await _services.GetRequiredService<KnowledgeArticleLifecycleHandler>().PublishedAsync(context);

                if (PublishRolledBack)
                {
                    article.Published = false;

                    return false;
                }

                _published = article;
                Published.Add(article.GetOrCreate<KnowledgeArticlePart>().Summary);

                return true;
            });

            var governance = new Mock<KnowledgeArticleGovernance>(Mock.Of<IServiceProvider>());
            governance.Setup(value => value.IsGovernedAsync(It.IsAny<ContentItem>())).ReturnsAsync(() => Governed);

            var requester = new DefaultHttpContext { User = TestSecurity.User("riley") };
            var shellHost = new Mock<IShellHost>();

            _services = new ServiceCollection()
                .AddSingleton(contents.Object)
                .AddSingleton(governance.Object)
                .AddSingleton<KnowledgeArticlePublishGate>()
                .AddSingleton<IApprovalService>(Approvals.Service)
                .AddSingleton<IApprovalRequestManager>(Approvals.Manager)
                .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = requester })
                .AddSingleton<IKnowledgeArticleApprovalGateway, KnowledgeArticleApprovalGateway>()
                .AddSingleton<INotifier>(new RecordingNotifier())
                .AddSingleton<IStringLocalizer<KnowledgeArticleApprovalHandler>>(RecipeRoundTrip.Localizer<KnowledgeArticleApprovalHandler>())
                .AddSingleton<IStringLocalizer<KnowledgeArticleApprovalGateway>>(RecipeRoundTrip.Localizer<KnowledgeArticleApprovalGateway>())
                .AddSingleton<IHtmlLocalizer<KnowledgeArticleLifecycleHandler>>(new EchoHtmlLocalizer<KnowledgeArticleLifecycleHandler>())
                .AddSingleton<Microsoft.Extensions.Logging.ILogger<KnowledgeArticleLifecycleHandler>>(NullLogger<KnowledgeArticleLifecycleHandler>.Instance)
                .AddLazy<IContentManager>()
                .AddLazy<IEnumerable<IKnowledgeArticleLifecycleObserver>>()
                .AddLazy<IKnowledgeArticleApprovalGateway>()
                .AddSingleton<KnowledgeArticleLifecycleHandler>()
                .AddSingleton(shellHost.Object)
                .BuildServiceProvider();

            // Each request is a shell scope; what it defers runs in another, which the host makes.
            _shell = new ShellContext
            {
                Settings = new ShellSettings { Name = "Default" },
                ServiceProvider = _services,
                IsActivated = true,
            };
            shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(_shell));
            Handler = ActivatorUtilities.CreateInstance<KnowledgeArticleApprovalHandler>(_services);
            Approvals.Types.Others[KnowledgeLifecycleConstants.ApprovalType] = Handler;

            _loaded = new ContentItem
            {
                ContentItemId = ArticleId,
                ContentItemVersionId = ArticleId + "-v1",
                ContentType = KnowledgeBaseConstants.ArticleType,
                DisplayText = "Reset a password",
                Latest = true,
            };
            _loaded.Apply(new TitlePart { Title = "Reset a password" });
            _loaded.Apply(new KnowledgeArticlePart { Summary = "The reviewed text." });
            _loaded.Apply(new KnowledgeArticleLifecyclePart { OwnerId = "owner" });
        }

        public ApprovalsTestContext Approvals { get; }

        public KnowledgeArticleApprovalHandler Handler { get; }

        public Action<ContentItem> OnUpdated { get; init; }

        public List<string> Published { get; } = [];

        public bool Governed { get; set; } = true;

        public bool PublishRolledBack { get; set; }

        public bool IgnoresCancel { get; init; }

        // What reacts to the publish within the same request.
        public Func<Task> DuringPublish { get; set; }

        public Task PublishAsync()
            => RunAsync(async () => await _services.GetRequiredService<IContentManager>().PublishAsync(Load()));

        public Task AskAsWorkflowAsync()
            => RunAsync(AskAsync);

        // What the workflow Request approval task submits.
        public async Task AskAsync()
        {
            var result = await Approvals.Service.RequestAsync(new ApprovalSubmission
            {
                SubjectKind = KnowledgeLifecycleConstants.ApprovalType,
                SubjectId = ArticleId,
                Title = "Publish the article",
            }, TestSecurity.User("riley"), TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        }

        public Task EditAsync(Action<ContentItem> edit)
            => RunAsync(() =>
            {
                edit(Load());

                return Task.CompletedTask;
            });

        public async Task<ApprovalResult> DecideAsync(ApprovalRequest request, ApprovalDecisionKind kind)
        {
            ApprovalResult result = null;

            await RunAsync(async () => result = await Approvals.Service.DecideAsync(request, TestSecurity.User("pat"), kind, "My note.", TestContext.Current.CancellationToken));

            return result;
        }

        public Task<ApprovalRequest> PendingAsync()
            => Approvals.Store.FindPendingAsync(KnowledgeLifecycleConstants.ApprovalType, ArticleId, null, TestContext.Current.CancellationToken);

        public Task<ContentItem> LatestAsync()
            => Task.FromResult(Load());

        public async Task<KnowledgeArticleState> StateAsync()
            => (await LatestAsync()).GetOrCreate<KnowledgeArticleLifecyclePart>().State;

        // One instance per request, as the session gives.
        private ContentItem Load()
            => _loaded ??= JConvert.DeserializeObject<ContentItem>(_stored);

        private async Task RunAsync(Func<Task> work)
        {
            await new ShellScope(_shell).UsingAsync(async _ => await work());
            _stored = JConvert.SerializeObject(Load());
            _loaded = null;
        }
    }
}
