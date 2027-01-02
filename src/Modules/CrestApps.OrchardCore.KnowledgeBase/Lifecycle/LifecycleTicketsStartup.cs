using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Create Article from a ticket, the ticket's Knowledge panel and the DocumentedBy link kind.
/// </summary>
[Feature(KnowledgeLifecycleConstants.Feature)]
[RequireFeatures(TicketsConstants.Features.Tickets)]
public sealed class LifecycleTicketsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordLinkKind(
            KnowledgeLifecycleConstants.DocumentedBy,
            KnowledgeLifecycleConstants.Documents,
            LocalizationSource.Create<LifecycleTicketsStartup>("Documented by"),
            LocalizationSource.Create<LifecycleTicketsStartup>("Documents"));
        services.TryAddScoped<KnowledgeArticleDrafts>();
        services.AddContentPart<global::CrestApps.OrchardCore.Tickets.Models.TicketPart>()
            .UseDisplayDriver<TicketKnowledgeArticlesDisplayDriver>();
    }
}
