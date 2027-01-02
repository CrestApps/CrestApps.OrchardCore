using CrestApps.OrchardCore.KnowledgeBase.Models;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Keeps an article's lifecycle state with its publishing: publishing an article of a governed category is held for
/// approval (it is in review meanwhile) unless the approval publishes it or an import brings it in; a published article
/// is Published; an article unpublished to retire it is Retired, otherwise a Draft again.
/// </summary>
public sealed class KnowledgeArticleLifecycleHandler : ContentHandlerBase
{
    private readonly KnowledgeArticleGovernance _governance;
    private readonly KnowledgeArticlePublishGate _gate;
    private readonly Lazy<IContentManager> _contentManager;
    private readonly Lazy<IEnumerable<IKnowledgeArticleLifecycleObserver>> _observers;
    private readonly Lazy<IKnowledgeArticleApprovalGateway> _approvals;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleLifecycleHandler"/> class.
    /// </summary>
    public KnowledgeArticleLifecycleHandler(
        KnowledgeArticleGovernance governance,
        KnowledgeArticlePublishGate gate,
        Lazy<IContentManager> contentManager,
        Lazy<IEnumerable<IKnowledgeArticleLifecycleObserver>> observers,
        ILogger<KnowledgeArticleLifecycleHandler> logger,
        IHtmlLocalizer<KnowledgeArticleLifecycleHandler> htmlLocalizer,
        Lazy<IKnowledgeArticleApprovalGateway> approvals = null,
        INotifier notifier = null)
    {
        _governance = governance;
        _gate = gate;
        _contentManager = contentManager;
        _observers = observers;
        _approvals = approvals;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
    }

    /// <inheritdoc/>
    public override Task ImportingAsync(ImportContentContext context)
    {
        // An import brings content in as it was published elsewhere. Orchard announces the publish after it replaced the
        // previous version and does not ask whether it was canceled, so it is not held.
        _gate.BeginImport(context.ContentItem.ContentItemId);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task ImportedAsync(ImportContentContext context)
    {
        _gate.EndImport(context.ContentItem.ContentItemId);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task PublishingAsync(PublishContentContext context)
    {
        var article = context.ContentItem;

        if (!article.Has<KnowledgeArticlePart>() || !article.Has<KnowledgeArticleLifecyclePart>())
        {
            return;
        }

        var part = article.GetOrCreate<KnowledgeArticleLifecyclePart>();

        // What an earlier publish of this request noted no longer counts.
        _gate.TakeSuperseded(article.ContentItemId);

        var gateway = _gate.IsApproved(article.ContentItemId) ? null : _approvals?.Value;

        if (gateway is not null && !_gate.IsImporting(article.ContentItemId) && await _governance.IsGovernedAsync(article))
        {
            // Held: the approval publishes it. It is in review meanwhile, unless the request was refused.
            context.Cancel = true;

            // Creating a content item published saves it as published first and does not ask whether the publish was
            // canceled, so it is made a draft again. A publish of a draft has not marked it published yet.
            article.Published = false;

            var contentManager = _contentManager.Value;
            var previous = part.State;

            // Saved first: what other modules complete on a save, such as Autoroute's path, is then part of what the
            // approvers are asked about, not a change made after it.
            part.State = KnowledgeArticleState.InReview;
            article.Apply(part);
            await contentManager.UpdateAsync(article);

            var errors = await gateway.RequestAsync(article);

            // Asking about a changed article withdraws the earlier request, which makes the article a draft again.
            part = article.GetOrCreate<KnowledgeArticleLifecyclePart>();

            var state = errors.Count == 0
                ? KnowledgeArticleState.InReview
                : part.State == KnowledgeArticleState.InReview ? previous : part.State;

            if (part.State != state)
            {
                part.State = state;
                article.Apply(part);
                await contentManager.UpdateAsync(article);
            }

            if (_notifier is not null)
            {
                await (errors.Count == 0
                    ? _notifier.WarningAsync(H["The article's category needs approval before it is published. Approval was asked; the article is published once approved."])
                    : _notifier.ErrorAsync(H["The article's category needs approval before it is published, and approval couldn't be asked: {0}", string.Join(" ", errors)]));
            }

            await TellAsync(article, previous, part.State);

            return;
        }

        // Published other than by an approval: what is asked about it now is withdrawn once it is published. Read before
        // anyone hears of the publish, so a request made because of it is kept.
        if (gateway is not null)
        {
            _gate.Supersede(article.ContentItemId, await gateway.ListPendingRequestIdsAsync(article.ContentItemId));
        }

        var before = part.State;

        part.State = KnowledgeArticleState.Published;
        article.Apply(part);

        await TellAsync(article, before, part.State);
    }

    /// <inheritdoc/>
    public override Task PublishedAsync(PublishContentContext context)
    {
        var articleId = context.ContentItem.ContentItemId;
        var requestIds = _gate.TakeSuperseded(articleId);

        // After the request's work, so a publish that was not saved withdraws nothing. A held publish noted nothing,
        // whether or not the caller honors that it was canceled.
        if (requestIds.Count > 0)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider
                .GetRequiredService<IKnowledgeArticleApprovalGateway>()
                .WithdrawIfPublishedAsync(articleId, requestIds));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task UnpublishedAsync(PublishContentContext context)
    {
        var article = context.ContentItem;

        if (!article.Has<KnowledgeArticleLifecyclePart>())
        {
            return;
        }

        // The latest version keeps the state.
        var contentManager = _contentManager.Value;
        var latest = await contentManager.GetAsync(article.ContentItemId, VersionOptions.Latest) ?? article;
        var part = latest.GetOrCreate<KnowledgeArticleLifecyclePart>();
        var before = part.State;

        part.State = _gate.IsRetiring(article.ContentItemId) ? KnowledgeArticleState.Retired : KnowledgeArticleState.Draft;
        latest.Apply(part);
        await contentManager.UpdateAsync(latest);

        await TellAsync(latest, before, part.State);
    }

    private async Task TellAsync(ContentItem article, KnowledgeArticleState previous, KnowledgeArticleState current)
    {
        if (previous == current)
        {
            return;
        }

        foreach (var observer in _observers.Value)
        {
            try
            {
                await observer.StateChangedAsync(article, previous, current);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "A knowledge article lifecycle observer failed.");
            }
        }
    }
}
