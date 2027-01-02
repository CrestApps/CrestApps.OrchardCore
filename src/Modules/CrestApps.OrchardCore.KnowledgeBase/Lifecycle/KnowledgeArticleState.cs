namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Where an article is in its life.
/// </summary>
public enum KnowledgeArticleState
{
    /// <summary>
    /// Being written; readers don't see it.
    /// </summary>
    Draft,

    /// <summary>
    /// Waiting for the approval its governed category asks before it is published.
    /// </summary>
    InReview,

    /// <summary>
    /// Published.
    /// </summary>
    Published,

    /// <summary>
    /// Taken out of the help center on purpose; it stays for the record.
    /// </summary>
    Retired,
}
