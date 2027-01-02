using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The fields of <see cref="RetireKnowledgeArticleTask"/>.
/// </summary>
public class RetireKnowledgeArticleTaskViewModel
{
    public string ArticleIdExpression { get; set; }
}
