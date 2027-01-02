using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The governance editor of a category.
/// </summary>
public class KnowledgeCategoryGovernanceViewModel
{
    public bool RequiresApproval { get; set; }
}
