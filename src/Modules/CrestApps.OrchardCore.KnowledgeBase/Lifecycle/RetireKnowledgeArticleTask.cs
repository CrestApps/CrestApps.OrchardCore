using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Retires an article: it leaves the help center and stays, Retired, for the record. Its field is Liquid giving the
/// article's content item id.
/// </summary>
public sealed class RetireKnowledgeArticleTask : TaskActivity<RetireKnowledgeArticleTask>
{
    private readonly IContentManager _contentManager;
    private readonly KnowledgeArticlePublishGate _gate;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;
    private readonly IStringLocalizer S;

    public RetireKnowledgeArticleTask(IContentManager contentManager, KnowledgeArticlePublishGate gate, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RetireKnowledgeArticleTask> stringLocalizer)
    {
        _contentManager = contentManager;
        _gate = gate;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    public override LocalizedString DisplayText => S["Retire Knowledge Article"];

    public override LocalizedString Category => S["Knowledge base"];

    /// <summary>
    /// Gets or sets the Liquid that gives the article's content item id.
    /// </summary>
    public string ArticleIdExpression
    {
        get => GetProperty(() => "{{ Workflow.Input.ContentItemId }}");
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Failed"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(ArticleIdExpression), workflowContext, null))?.Trim();

        if (string.IsNullOrEmpty(id) || await _contentManager.GetAsync(id, VersionOptions.Published) is not { } article || !article.Has<KnowledgeArticleLifecyclePart>())
        {
            workflowContext.LastResult = S["The published article wasn't found."].Value;

            return Outcome("Failed");
        }

        _gate.Retire(article.ContentItemId);
        await _contentManager.UnpublishAsync(article);

        return Outcome("Done");
    }
}
