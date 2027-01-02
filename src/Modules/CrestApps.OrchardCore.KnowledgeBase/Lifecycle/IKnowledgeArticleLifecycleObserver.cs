using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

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
