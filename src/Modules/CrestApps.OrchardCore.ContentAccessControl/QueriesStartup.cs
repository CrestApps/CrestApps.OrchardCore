using CrestApps.OrchardCore.ContentAccessControl.Queries;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Takes out of the results of a query (Liquid, Razor, the queries API, GraphQL, workflows) the restricted content items
/// the reader may not open, filtering a query run outside a request as an anonymous visitor's. It wraps the query
/// manager the Queries feature registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.QueriesCore)]
public sealed class QueriesStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<IQueryManager>(services, (serviceProvider, inner) => new RestrictedContentQueryManager(
            inner,
            serviceProvider.GetRequiredService<IContentDefinitionManager>(),
            serviceProvider.GetRequiredService<IContentAccessQueryFilter>()));
    }
}
