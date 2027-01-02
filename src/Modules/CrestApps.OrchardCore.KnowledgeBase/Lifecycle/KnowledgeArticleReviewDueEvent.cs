using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Starts when an article is due for review, with each step of its follow-up, after its owner was told. Input:
/// ContentItemId, Title, OwnerId, ReviewDate (yyyy-MM-dd).
/// </summary>
public sealed class KnowledgeArticleReviewDueEvent : EventActivity
{
    private readonly IStringLocalizer S;

    public KnowledgeArticleReviewDueEvent(IStringLocalizer<KnowledgeArticleReviewDueEvent> stringLocalizer) => S = stringLocalizer;

    public override string Name => nameof(KnowledgeArticleReviewDueEvent);

    public override LocalizedString DisplayText => S["Knowledge Article Review Due"];

    public override LocalizedString Category => S["Knowledge base"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => [new Outcome(S["Done"])];

    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => Outcome("Done");
}
