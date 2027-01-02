namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The names of the Knowledge Base Lifecycle feature.
/// </summary>
public static class KnowledgeLifecycleConstants
{
    /// <summary>
    /// The Knowledge Base Lifecycle feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.KnowledgeBase.Lifecycle";

    /// <summary>
    /// The approval type of publishing an article of a governed category.
    /// </summary>
    public const string ApprovalType = "KnowledgeArticle";

    /// <summary>
    /// The record link kind from a ticket to the article that documents it.
    /// </summary>
    public const string DocumentedBy = "DocumentedBy";

    /// <summary>
    /// The record link kind from an article to the ticket it documents: the inverse of <see cref="DocumentedBy"/>.
    /// </summary>
    public const string Documents = "Documents";

    /// <summary>
    /// The part of an article's lifecycle.
    /// </summary>
    public const string PartName = "KnowledgeArticleLifecyclePart";

    /// <summary>
    /// The part a governed category's term carries.
    /// </summary>
    public const string GovernancePartName = "KnowledgeCategoryGovernancePart";

    /// <summary>
    /// The kind of follow-up that reminds an article's owner to review it, when the Follow-ups feature is on. It is
    /// stored on every follow-up, so it never changes.
    /// </summary>
    public const string ReviewFollowUpKind = "KnowledgeArticleReview";
}
