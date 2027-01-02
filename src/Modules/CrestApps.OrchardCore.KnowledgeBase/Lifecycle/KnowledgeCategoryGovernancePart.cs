using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Makes a knowledge base category governed: publishing an article in it, or in a category under it, needs an approval
/// of the <see cref="KnowledgeLifecycleConstants.ApprovalType"/> type.
/// </summary>
public sealed class KnowledgeCategoryGovernancePart : ContentPart
{
    /// <summary>
    /// Gets or sets whether publishing an article of the category needs approval.
    /// </summary>
    public bool RequiresApproval { get; set; }
}
