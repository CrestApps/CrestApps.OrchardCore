using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Tickets;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Publishing an article of a governed category asks Approvals.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class LifecycleApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<IKnowledgeArticleApprovalGateway, KnowledgeArticleApprovalGateway>();
        services.AddLazy<IKnowledgeArticleApprovalGateway>();
        services.AddDisplayDriver<ApprovalRequest, KnowledgeArticleApprovalDisplayDriver>();
        services.AddApprovalType<KnowledgeArticleApprovalHandler>(KnowledgeLifecycleConstants.ApprovalType, type =>
        {
            type.DisplayName = LocalizationSource.Create<LifecycleApprovalsStartup>("Knowledge article");
            type.Description = LocalizationSource.Create<LifecycleApprovalsStartup>("Publishing an article of a governed knowledge base category.");

            // A forwarded e-mail must not be enough to publish an article.
            type.RequireSignedInDecision = true;
        });
    }
}
