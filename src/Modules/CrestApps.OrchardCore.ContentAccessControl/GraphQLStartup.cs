using CrestApps.OrchardCore.ContentAccessControl.GraphQL;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.GraphQL;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Keeps GraphQL content item lists to what the reader may open, in the query, so their paging stays right.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ApisGraphQL)]
public sealed class GraphQLStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddGraphQLFilterType<ContentItem, ContentAccessGraphQLFilter>();
    }
}
