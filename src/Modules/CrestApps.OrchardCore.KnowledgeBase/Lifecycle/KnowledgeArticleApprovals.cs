using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Asks Approvals to publish an article of a governed category: a request of the <c>KnowledgeArticle</c> type about the
/// article, decided by the policy that matches it.
/// </summary>
internal sealed class KnowledgeArticleApprovalGateway : IKnowledgeArticleApprovalGateway
{
    private readonly IApprovalService _approvals;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public KnowledgeArticleApprovalGateway(IApprovalService approvals, IHttpContextAccessor httpContextAccessor)
    {
        _approvals = approvals;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<IReadOnlyList<string>> RequestAsync(ContentItem article, CancellationToken cancellationToken = default)
    {
        var owner = article.GetOrCreate<KnowledgeArticleLifecyclePart>().OwnerId;
        var result = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = KnowledgeLifecycleConstants.ApprovalType,
            SubjectId = article.ContentItemId,
            SubjectVersion = article.ContentItemVersionId,
            Title = article.DisplayText,
            SubjectUserIds = string.IsNullOrEmpty(owner) ? [] : [owner],
        }, _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        return result.Errors;
    }
}

/// <summary>
/// The <c>KnowledgeArticle</c> approval type: approving publishes the article's latest version, refusing makes it a
/// draft again.
/// </summary>
internal sealed class KnowledgeArticleApprovalHandler : ApprovalTypeHandlerBase
{
    private readonly IServiceProvider _services;

    public KnowledgeArticleApprovalHandler(IServiceProvider services)
    {
        _services = services;
    }

    public override async Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
    {
        var contentManager = _services.GetRequiredService<IContentManager>();

        if (await contentManager.GetAsync(request.SubjectId, VersionOptions.Latest) is not { } article)
        {
            return;
        }

        _services.GetRequiredService<KnowledgeArticlePublishGate>().Approve(article.ContentItemId);
        await contentManager.PublishAsync(article);
    }

    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => BackToDraftAsync(request);

    public override Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => BackToDraftAsync(request);

    public override Task<string> GetSubjectUrlAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult($"Admin/Contents/ContentItems/{request.SubjectId}/Edit");

    private async Task BackToDraftAsync(ApprovalRequest request)
    {
        var contentManager = _services.GetRequiredService<IContentManager>();

        if (await contentManager.GetAsync(request.SubjectId, VersionOptions.Latest) is { } article
            && article.TryGet<KnowledgeArticleLifecyclePart>(out var part)
            && part.State == KnowledgeArticleState.InReview)
        {
            part.State = KnowledgeArticleState.Draft;
            article.Apply(part);
            await contentManager.UpdateAsync(article);
        }
    }
}
