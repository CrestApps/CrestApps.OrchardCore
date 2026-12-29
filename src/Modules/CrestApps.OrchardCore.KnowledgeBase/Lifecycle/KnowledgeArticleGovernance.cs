using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentFields.Taxonomies;
using CrestApps.OrchardCore.KnowledgeBase.Indexes;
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
/// Asks approval to publish an article of a governed category. The Knowledge Base Lifecycle feature implements it with
/// Approvals when that feature is on; without one, governed articles publish as any other.
/// </summary>
public interface IKnowledgeArticleApprovalGateway
{
    /// <summary>
    /// Asks approval to publish an article.
    /// </summary>
    /// <param name="article">The article's version to publish.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it couldn't be asked, or none when it was.</returns>
    Task<IReadOnlyList<string>> RequestAsync(ContentItem article, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether an article changed since approval was asked, so its pending request can't be decided any more and
    /// publishing it again asks about it as it is now.
    /// </summary>
    /// <param name="article">The latest version of the article.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when nothing is asked, or the request is about the article as it is.</returns>
    Task<bool> HasChangedSinceRequestAsync(ContentItem article, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    /// <summary>
    /// Lists the requests still pending about an article.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Their ids.</returns>
    Task<IReadOnlyList<string>> ListPendingRequestIdsAsync(string contentItemId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>
    /// Withdraws requests about an article that was published without them, such as under a category that needs no
    /// approval any more: there is nothing left to decide. Does nothing while the article is not published.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <param name="requestIds">The requests that were pending when it was published.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task WithdrawIfPublishedAsync(string contentItemId, IReadOnlyList<string> requestIds, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Told when an article moves to another state, after the work: workflows react to it.
/// </summary>
public interface IKnowledgeArticleLifecycleObserver
{
    /// <summary>
    /// An article moved to another state.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="previous">The state it had.</param>
    /// <param name="current">The state it has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task StateChangedAsync(ContentItem article, KnowledgeArticleState previous, KnowledgeArticleState current, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// An article is due for review: a step of its follow-up went out, after its owner was told.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task ReviewDueAsync(ContentItem article, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// The articles of the request that may publish or be retired: one approved to publish (the approval publishes it), one
/// being imported, one being retired. Kept for the request.
/// </summary>
public sealed class KnowledgeArticlePublishGate
{
    private readonly HashSet<string> _approved = new(StringComparer.Ordinal);
    private readonly HashSet<string> _retiring = new(StringComparer.Ordinal);
    private readonly HashSet<string> _importing = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _superseded = new(StringComparer.Ordinal);

    /// <summary>
    /// Lets an article publish in this request although its category is governed.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void Approve(string contentItemId) => _approved.Add(contentItemId);

    /// <summary>
    /// Gets whether an article may publish although its category is governed.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>Whether it may.</returns>
    public bool IsApproved(string contentItemId) => _approved.Contains(contentItemId);

    /// <summary>
    /// Marks an article as being imported, so it publishes as it was imported although its category is governed.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void BeginImport(string contentItemId) => _importing.Add(contentItemId);

    /// <summary>
    /// Ends the import of an article.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void EndImport(string contentItemId) => _importing.Remove(contentItemId);

    /// <summary>
    /// Gets whether an article is being imported.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>Whether it is.</returns>
    public bool IsImporting(string contentItemId) => _importing.Contains(contentItemId);

    /// <summary>
    /// Marks an article as being retired, so its unpublishing retires it.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    public void Retire(string contentItemId) => _retiring.Add(contentItemId);

    /// <summary>
    /// Gets whether an article is being retired.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>Whether it is.</returns>
    public bool IsRetiring(string contentItemId) => _retiring.Contains(contentItemId);

    /// <summary>
    /// Notes the requests pending about an article that publishes without them, to withdraw once it is published.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <param name="requestIds">The requests.</param>
    public void Supersede(string contentItemId, IReadOnlyList<string> requestIds) => _superseded[contentItemId] = requestIds;

    /// <summary>
    /// Takes the requests noted for an article, leaving none.
    /// </summary>
    /// <param name="contentItemId">The article.</param>
    /// <returns>The requests.</returns>
    public IReadOnlyList<string> TakeSuperseded(string contentItemId)
        => _superseded.Remove(contentItemId, out var requestIds) ? requestIds : [];
}

/// <summary>
/// Reads whether an article's category is governed: the category or one above it carries
/// <see cref="KnowledgeCategoryGovernancePart.RequiresApproval"/>.
/// </summary>
public class KnowledgeArticleGovernance
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleGovernance"/> class.
    /// </summary>
    /// <param name="services">The services; the content manager is resolved when used, as a content handler uses this
    /// class and the content manager is built from the content handlers.</param>
    public KnowledgeArticleGovernance(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>
    /// Returns whether publishing an article needs approval.
    /// </summary>
    /// <param name="article">The article.</param>
    /// <returns>Whether its category, or one above it, is governed.</returns>
    public virtual async Task<bool> IsGovernedAsync(ContentItem article)
    {
        var termId = KnowledgeArticleIndexProvider.CategoryOf(article);

        if (string.IsNullOrEmpty(termId)
            || ((JsonObject)article.Content)?[article.ContentType]?[KnowledgeBaseConstants.CategoryField]?["TaxonomyContentItemId"]?.GetValue<string>() is not { Length: > 0 } taxonomyId
            || await _services.GetRequiredService<IContentManager>().GetAsync(taxonomyId, VersionOptions.Published) is not { } taxonomy)
        {
            return false;
        }

        var tree = TaxonomyTermTree.From(taxonomy);
        var node = tree.Nodes.FirstOrDefault(candidate => candidate.Id == termId);

        if (node is null)
        {
            return false;
        }

        var byId = tree.Nodes.ToDictionary(candidate => candidate.Id, StringComparer.Ordinal);

        foreach (var id in new[] { node.Id }.Concat(node.AncestorIds ?? []))
        {
            if (byId.GetValueOrDefault(id)?.Content?[KnowledgeLifecycleConstants.GovernancePartName]?["RequiresApproval"] is JsonValue value
                && value.TryGetValue<bool>(out var requiresApproval)
                && requiresApproval)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Keeps an article's lifecycle state with its publishing: publishing an article of a governed category is held for
/// approval (it is in review meanwhile) unless the approval publishes it or an import brings it in; a published article
/// is Published; an article unpublished to retire it is Retired, otherwise a Draft again.
/// </summary>
public sealed class KnowledgeArticleLifecycleHandler : ContentHandlerBase
{
    private readonly KnowledgeArticleGovernance _governance;
    private readonly KnowledgeArticlePublishGate _gate;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleLifecycleHandler"/> class.
    /// </summary>
    public KnowledgeArticleLifecycleHandler(
        KnowledgeArticleGovernance governance,
        KnowledgeArticlePublishGate gate,
        IServiceProvider services,
        ILogger<KnowledgeArticleLifecycleHandler> logger,
        IHtmlLocalizer<KnowledgeArticleLifecycleHandler> htmlLocalizer)
    {
        _governance = governance;
        _gate = gate;
        _services = services;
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

        var gateway = _gate.IsApproved(article.ContentItemId) ? null : _services.GetService<IKnowledgeArticleApprovalGateway>();

        if (gateway is not null && !_gate.IsImporting(article.ContentItemId) && await _governance.IsGovernedAsync(article))
        {
            // Held: the approval publishes it. It is in review meanwhile, unless the request was refused.
            context.Cancel = true;

            // Creating a content item published saves it as published first and does not ask whether the publish was
            // canceled, so it is made a draft again. A publish of a draft has not marked it published yet.
            article.Published = false;

            var contentManager = _services.GetRequiredService<IContentManager>();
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

            if (_services.GetService<INotifier>() is { } notifier)
            {
                await (errors.Count == 0
                    ? notifier.WarningAsync(H["The article's category needs approval before it is published. Approval was asked; the article is published once approved."])
                    : notifier.ErrorAsync(H["The article's category needs approval before it is published, and approval couldn't be asked: {0}", string.Join(" ", errors)]));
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
        var contentManager = _services.GetRequiredService<IContentManager>();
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

        foreach (var observer in _services.GetServices<IKnowledgeArticleLifecycleObserver>())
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
