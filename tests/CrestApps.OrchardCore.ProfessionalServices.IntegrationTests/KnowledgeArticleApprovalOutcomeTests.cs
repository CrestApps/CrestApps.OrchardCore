using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// What becomes of the approval of a knowledge article on a real tenant: a request a workflow made, which names no
/// version, can be decided, and one an article no longer needs is withdrawn once it is published.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class KnowledgeArticleApprovalOutcomeTests
{
    private const string PolicyName = "ArticleOutcomeApproval";

    private readonly ProfessionalServicesTestHost _host;

    public KnowledgeArticleApprovalOutcomeTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task RequestMadeWithoutAVersion_ApprovedByAnApprover_PublishesTheArticle()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync();
        var approverId = await PolicyDecidedByTheAdministratorAsync(tenant);
        var (articleId, requestId) = await _host.InTenantAsync(tenant, async services =>
        {
            var article = await DraftAsync(services);
            var asked = await services.GetRequiredService<IApprovalService>().RequestAsync(new ApprovalSubmission
            {
                Policy = PolicyName,
                SubjectKind = KnowledgeLifecycleConstants.ApprovalType,
                SubjectId = article.ContentItemId,
                Title = "Publish the article",
            }, new ClaimsPrincipal(), TestContext.Current.CancellationToken);

            Assert.True(asked.Succeeded, string.Join(" ", asked.Errors));

            return (article.ContentItemId, asked.Request.ItemId);
        });

        // Act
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
            Assert.NotNull(await services.GetRequiredService<IContentManager>().GetAsync(articleId, VersionOptions.Published));
        });
    }

    [Fact]
    public async Task PublishingAnArticleNoCategoryGoverns_WithdrawsWhatWasAskedAboutIt()
    {
        // Arrange: approval was asked, and nothing governs the article now.
        var tenant = await _host.CreateTenantAsync();
        await PolicyDecidedByTheAdministratorAsync(tenant);
        var articleId = await _host.InTenantAsync(tenant, async services =>
        {
            var article = await DraftAsync(services);
            var errors = await services.GetRequiredService<IKnowledgeArticleApprovalGateway>().RequestAsync(article, TestContext.Current.CancellationToken);

            Assert.True(errors.Count == 0, string.Join(" ", errors));

            return article.ContentItemId;
        });

        // Act
        await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            await contentManager.PublishAsync(await contentManager.GetAsync(articleId, VersionOptions.Latest));
        });

        // Assert
        await _host.InTenantAsync(tenant, async services =>
        {
            var requests = await services.GetRequiredService<IApprovalRequestManager>().ListBySubjectAsync(KnowledgeLifecycleConstants.ApprovalType, articleId, TestContext.Current.CancellationToken);

            Assert.Equal(ApprovalStatus.Canceled, Assert.Single(requests).Status);
            Assert.NotNull(await services.GetRequiredService<IContentManager>().GetAsync(articleId, VersionOptions.Published));
        });
    }

    private static async Task<ContentItem> DraftAsync(IServiceProvider services)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var article = await contentManager.NewAsync(KnowledgeBaseConstants.ArticleType);

        article.DisplayText = "Replace the backup tape";
        await contentManager.CreateAsync(article, VersionOptions.Draft);

        return article;
    }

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
