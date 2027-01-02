using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Indexes;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Title.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The ways of publishing an article of a governed category that do not ask whether the publish was canceled, on a real
/// tenant: creating it published is still held for approval, while an import brings it in published, as it was.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class KnowledgeArticleGovernedPublishTests
{
    private const string PolicyName = "GovernedPublishApproval";

    private const string TermId = "governed-publish-category";

    private readonly ProfessionalServicesTestHost _host;

    public KnowledgeArticleGovernedPublishTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task CreatingAnArticlePublished_InAGovernedCategory_KeepsItADraftUntilItIsApproved()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var approverId = await PolicyDecidedByTheAdministratorAsync(tenant);
        var taxonomyId = await GovernedCategoryAsync(tenant);

        // Act: as the createContentItem script function does when told to publish.
        var articleId = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var article = await ArticleAsync(contentManager, taxonomyId, "Restore a deleted mailbox");

            await contentManager.CreateAsync(article, VersionOptions.Published);

            return article.ContentItemId;
        });

        // Assert: nothing is published, and approval is asked.
        var requestId = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            Assert.Null(await contentManager.GetAsync(articleId, VersionOptions.Published));

            var draft = await contentManager.GetAsync(articleId, VersionOptions.Latest);

            Assert.False(draft.Published);
            Assert.Equal(KnowledgeArticleState.InReview, draft.GetOrCreate<KnowledgeArticleLifecyclePart>().State);

            // The help center's search never shows it.
            Assert.Equal(0, await SearchRowsAsync(services, articleId));

            var request = Assert.Single(await RequestsAsync(services, articleId));

            Assert.Equal(ApprovalStatus.Pending, request.Status);

            return request.ItemId;
        });

        // Act: the approver approves the request, which is about the article as it was saved.
        await _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var approver = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await users.FindByIdAsync(approverId));
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(requestId, TestContext.Current.CancellationToken);
            var decided = await services.GetRequiredService<IApprovalService>().DecideAsync(request, approver, ApprovalDecisionKind.Approve, "Fine.", TestContext.Current.CancellationToken);

            Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        });

        // Assert
        await _host.InTenantAsync(tenant, async services =>
        {
            var published = await services.GetRequiredService<IContentManager>().GetAsync(articleId, VersionOptions.Published);

            Assert.NotNull(published);
            Assert.Equal(KnowledgeArticleState.Published, published.GetOrCreate<KnowledgeArticleLifecyclePart>().State);
            Assert.Equal(1, await SearchRowsAsync(services, articleId));
        });
    }

    [Fact]
    public async Task ImportingAPublishedArticle_InAGovernedCategory_PublishesItWithoutAskingApproval()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        await PolicyDecidedByTheAdministratorAsync(tenant);
        var taxonomyId = await GovernedCategoryAsync(tenant);
        var articleId = UniqueId.GenerateId();
        var versionId = UniqueId.GenerateId();

        // Act: a new version, as a recipe's or a deployment's Content step brings it.
        await _host.InTenantAsync(tenant, services => ImportAsync(services, taxonomyId, articleId, versionId, "Reset a mailbox rule"));

        // Assert
        await AssertPublishedWithoutApprovalAsync(tenant, articleId, "Reset a mailbox rule");

        // Act: the same version changed, imported again.
        await _host.InTenantAsync(tenant, services => ImportAsync(services, taxonomyId, articleId, versionId, "Reset a mailbox rule again"));

        // Assert
        await AssertPublishedWithoutApprovalAsync(tenant, articleId, "Reset a mailbox rule again");
    }

    [Fact]
    public async Task ImportingAnArticleAwaitingApproval_AsPublished_WithdrawsItsRequest()
    {
        // Arrange: approval is asked about a draft.
        var tenant = await _host.CreateTenantAsync();
        await PolicyDecidedByTheAdministratorAsync(tenant);
        var taxonomyId = await GovernedCategoryAsync(tenant);
        var (articleId, versionId) = await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var article = await ArticleAsync(contentManager, taxonomyId, "Map a network drive");

            await contentManager.CreateAsync(article, VersionOptions.Draft);
            Assert.False(await contentManager.PublishAsync(article));

            return (article.ContentItemId, article.ContentItemVersionId);
        });

        // Act
        await _host.InTenantAsync(tenant, services => ImportAsync(services, taxonomyId, articleId, versionId, "Map a shared drive"));

        // Assert: published as imported, and nothing is left to decide.
        await _host.InTenantAsync(tenant, async services =>
        {
            var published = await services.GetRequiredService<IContentManager>().GetAsync(articleId, VersionOptions.Published);

            Assert.Equal("Map a shared drive", published.DisplayText);
            Assert.Equal(ApprovalStatus.Canceled, Assert.Single(await RequestsAsync(services, articleId)).Status);
        });
    }

    private static Task<int> SearchRowsAsync(IServiceProvider services, string articleId)
        => services.GetRequiredService<ISession>().QueryIndex<KnowledgeArticleIndex>(index => index.ContentItemId == articleId).CountAsync(TestContext.Current.CancellationToken);

    private static Task<IReadOnlyList<ApprovalRequest>> RequestsAsync(IServiceProvider services, string articleId)
        => services.GetRequiredService<IApprovalRequestManager>().ListBySubjectAsync(KnowledgeLifecycleConstants.ApprovalType, articleId, TestContext.Current.CancellationToken);

    private static async Task ImportAsync(IServiceProvider services, string taxonomyId, string articleId, string versionId, string title)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var article = await ArticleAsync(contentManager, taxonomyId, title);

        article.ContentItemId = articleId;
        article.ContentItemVersionId = versionId;
        article.Published = true;
        article.Latest = true;

        await contentManager.ImportAsync([article]);
    }

    private Task AssertPublishedWithoutApprovalAsync(TestTenant tenant, string articleId, string title)
        => _host.InTenantAsync(tenant, async services =>
        {
            var published = await services.GetRequiredService<IContentManager>().GetAsync(articleId, VersionOptions.Published);

            Assert.NotNull(published);
            Assert.Equal(title, published.DisplayText);
            Assert.Equal(KnowledgeArticleState.Published, published.GetOrCreate<KnowledgeArticleLifecyclePart>().State);
            Assert.Empty(await RequestsAsync(services, articleId));
        });

    private static async Task<ContentItem> ArticleAsync(IContentManager contentManager, string taxonomyId, string title)
    {
        var article = await contentManager.NewAsync(KnowledgeBaseConstants.ArticleType);

        article.DisplayText = title;
        article.Alter<TitlePart>(part => part.Title = title);
        ((JsonObject)article.Content)[KnowledgeBaseConstants.ArticleType] = new JsonObject
        {
            [KnowledgeBaseConstants.CategoryField] = new JsonObject
            {
                ["TaxonomyContentItemId"] = taxonomyId,
                ["TermContentItemIds"] = new JsonArray(TermId),
            },
        };

        return article;
    }

    // A term of the categories' taxonomy whose articles are approved before they are published.
    private Task<string> GovernedCategoryAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var taxonomies = await session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == "Taxonomy" && index.Latest).ListAsync();
            var taxonomy = taxonomies.Single(item => ((JsonObject)item.Content)["TaxonomyPart"]?["TermContentType"]?.GetValue<string>() == KnowledgeBaseConstants.CategoryTermType);
            var part = (JsonObject)((JsonObject)taxonomy.Content)["TaxonomyPart"];

            if (part["Terms"] is not JsonArray terms)
            {
                part["Terms"] = terms = [];
            }

            terms.Add(new JsonObject
            {
                ["ContentItemId"] = TermId,
                ["ContentType"] = KnowledgeBaseConstants.CategoryTermType,
                ["DisplayText"] = "Reviewed articles",
                ["TitlePart"] = new JsonObject { ["Title"] = "Reviewed articles" },
                [KnowledgeLifecycleConstants.GovernancePartName] = new JsonObject { [nameof(KnowledgeCategoryGovernancePart.RequiresApproval)] = true },
            });
            await session.SaveAsync(taxonomy);

            return taxonomy.ContentItemId;
        });

    // A policy for knowledge articles that the tenant's administrator decides.
    private Task<string> PolicyDecidedByTheAdministratorAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var administrator = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            policy.Name = PolicyName;
            policy.Title = "Decided by the administrator";
            policy.Types = [KnowledgeLifecycleConstants.ApprovalType];
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = administrator.UserId }];
            await policies.CreateAsync(policy, TestContext.Current.CancellationToken);

            return administrator.UserId;
        });
}
