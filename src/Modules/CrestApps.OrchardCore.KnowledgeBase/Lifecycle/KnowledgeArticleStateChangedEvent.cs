using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Starts when an article moves to another state. Input: ContentItemId, Title, State, Previous, OwnerId.
/// </summary>
public sealed class KnowledgeArticleStateChangedEvent : EventActivity
{
    private readonly IStringLocalizer S;

    public KnowledgeArticleStateChangedEvent(IStringLocalizer<KnowledgeArticleStateChangedEvent> stringLocalizer) => S = stringLocalizer;

    public override string Name => nameof(KnowledgeArticleStateChangedEvent);

    public override LocalizedString DisplayText => S["Knowledge Article State Changed"];

    public override LocalizedString Category => S["Knowledge base"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => [new Outcome(S["Done"])];

    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext) => Outcome("Done");
}
