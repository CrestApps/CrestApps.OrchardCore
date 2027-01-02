using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// An article's lifecycle: who owns it, when it is due for review, where it is in its life and whether it describes a
/// known error, with the problem ticket it belongs to.
/// </summary>
public sealed class KnowledgeArticleLifecyclePart : ContentPart
{
    /// <summary>
    /// Gets or sets the user who owns the article and is reminded to review it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the day the article is due for review.
    /// </summary>
    public DateOnly? ReviewDate { get; set; }

    /// <summary>
    /// Gets or sets where the article is in its life.
    /// </summary>
    public KnowledgeArticleState State { get; set; }

    /// <summary>
    /// Gets or sets whether the article describes a known error, with its workaround.
    /// </summary>
    public bool KnownError { get; set; }

    /// <summary>
    /// Gets or sets the problem ticket the known error belongs to.
    /// </summary>
    public string KnownErrorTicketId { get; set; }
}
