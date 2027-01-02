using OrchardCore.ContentManagement;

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
