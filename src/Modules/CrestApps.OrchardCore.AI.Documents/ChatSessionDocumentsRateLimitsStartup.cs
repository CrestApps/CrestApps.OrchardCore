using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Documents.Endpoints;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.AI.Documents;

/// <summary>
/// Holds each visitor to a number of chat session document requests when Orchard Core's Rate Limits feature is enabled.
/// </summary>
[Feature(AIConstants.Feature.ChatSessionDocuments)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class ChatSessionDocumentsRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(ChatSessionDocumentUploadOptions.RateLimitGroup, 30, TimeSpan.FromMinutes(10))
            .AddJsonRejectionHandler(AIConstants.RouteNames.ChatSessionUploadDocument, AIConstants.RouteNames.ChatSessionRemoveDocument));
    }
}
