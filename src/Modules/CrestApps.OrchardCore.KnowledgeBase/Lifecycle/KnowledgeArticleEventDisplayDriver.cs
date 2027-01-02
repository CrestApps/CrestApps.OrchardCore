using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Shows a knowledge article event in the workflow editor; it has nothing to set.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class KnowledgeArticleEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : EventActivity
{
}
