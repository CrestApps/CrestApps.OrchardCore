using OrchardCore.Workflows.Display;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The editor of <see cref="RetireKnowledgeArticleTask"/>.
/// </summary>
public sealed class RetireKnowledgeArticleTaskDisplayDriver : ActivityDisplayDriver<RetireKnowledgeArticleTask, RetireKnowledgeArticleTaskViewModel>
{
    protected override void EditActivity(RetireKnowledgeArticleTask activity, RetireKnowledgeArticleTaskViewModel model)
        => model.ArticleIdExpression = activity.ArticleIdExpression;

    protected override void UpdateActivity(RetireKnowledgeArticleTaskViewModel model, RetireKnowledgeArticleTask activity)
        => activity.ArticleIdExpression = model.ArticleIdExpression?.Trim();
}
