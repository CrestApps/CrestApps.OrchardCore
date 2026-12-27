using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Asks Approvals to publish an article of a governed category: a request of the <c>KnowledgeArticle</c> type about the
/// article as it is now (<see cref="KnowledgeArticleFingerprint"/>), decided by the policy that matches it.
/// </summary>
internal sealed class KnowledgeArticleApprovalGateway : IKnowledgeArticleApprovalGateway
{
    private readonly IApprovalService _approvals;
    private readonly IApprovalRequestManager _requests;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public KnowledgeArticleApprovalGateway(IApprovalService approvals, IApprovalRequestManager requests, IHttpContextAccessor httpContextAccessor)
    {
        _approvals = approvals;
        _requests = requests;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<IReadOnlyList<string>> RequestAsync(ContentItem article, CancellationToken cancellationToken = default)
    {
        var owner = article.GetOrCreate<KnowledgeArticleLifecyclePart>().OwnerId;
        var result = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = KnowledgeLifecycleConstants.ApprovalType,
            SubjectId = article.ContentItemId,
            SubjectVersion = KnowledgeArticleFingerprint.Compute(article),
            Title = article.DisplayText,
            SubjectUserIds = string.IsNullOrEmpty(owner) ? [] : [owner],
        }, _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        return result.Errors;
    }

    public async Task<bool> HasChangedSinceRequestAsync(ContentItem article, CancellationToken cancellationToken = default)
        => await _requests.FindPendingAsync(KnowledgeLifecycleConstants.ApprovalType, article.ContentItemId, cancellationToken: cancellationToken) is { } pending
            && !KnowledgeArticleApprovalHandler.IsAbout(pending, article);
}

/// <summary>
/// The <c>KnowledgeArticle</c> approval type: approving publishes the article, refusing makes it a draft again. A request
/// is about the article as it was when approval was asked, so no decision is taken once the article changed: publishing
/// it again asks about it as it is now.
/// </summary>
internal sealed class KnowledgeArticleApprovalHandler : ApprovalTypeHandlerBase
{
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public KnowledgeArticleApprovalHandler(IServiceProvider services, IStringLocalizer<KnowledgeArticleApprovalHandler> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns whether a request is about an article as it is now.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="article">The latest version of the article.</param>
    /// <returns><see langword="false"/> when the article changed since the request was made.</returns>
    public static bool IsAbout(ApprovalRequest request, ContentItem article)
        => string.Equals(request.SubjectVersion, KnowledgeArticleFingerprint.Compute(article), StringComparison.Ordinal);

    public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
    {
        var article = await _services.GetRequiredService<IContentManager>().GetAsync(context.Request.SubjectId, VersionOptions.Latest);

        if (article is null)
        {
            context.Refuse(S["The article no longer exists, so there is nothing to decide."]);
        }
        else if (!IsAbout(context.Request, article))
        {
            context.Refuse(S["The article changed after approval was asked, so this request can't be decided. Open the article and publish it again to ask for approval of the text as it is now."]);
        }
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
        => Task.FromResult($"~/Admin/Contents/ContentItems/{request.SubjectId}/Edit");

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

/// <summary>
/// Says on the page of a pending request that its article changed since approval was asked, with the way to ask again.
/// </summary>
internal sealed class KnowledgeArticleApprovalDisplayDriver : DisplayDriver<ApprovalRequest>
{
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public KnowledgeArticleApprovalDisplayDriver(IContentManager contentManager, IAuthorizationService authorizationService, IHttpContextAccessor httpContextAccessor)
    {
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override bool CanHandleModel(ApprovalRequest request)
        => string.Equals(request.SubjectKind, KnowledgeLifecycleConstants.ApprovalType, StringComparison.OrdinalIgnoreCase);

    public override async Task<IDisplayResult> DisplayAsync(ApprovalRequest request, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin
            || request.Status != ApprovalStatus.Pending
            || await _contentManager.GetAsync(request.SubjectId, VersionOptions.Latest) is not { } article
            || KnowledgeArticleApprovalHandler.IsAbout(request, article))
        {
            return null;
        }

        return Initialize<KnowledgeArticleChangedViewModel>("KnowledgeArticleChanged_DetailAdmin", async model =>
        {
            model.ArticleId = article.ContentItemId;
            model.CanPublish = await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, CommonPermissions.PublishContent, article);
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:1");
    }
}

/// <summary>
/// An article that changed since approval was asked.
/// </summary>
public class KnowledgeArticleChangedViewModel
{
    [BindNever]
    public string ArticleId { get; set; }

    [BindNever]
    public bool CanPublish { get; set; }
}
