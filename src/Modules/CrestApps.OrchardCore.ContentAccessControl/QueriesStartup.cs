using CrestApps.OrchardCore.ContentAccessControl.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Takes out of the results of a query (Liquid, Razor, the queries API, GraphQL) every content item the reader may not
/// view. It wraps the query manager the Queries feature registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.QueriesCore)]
public sealed class QueriesStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ContentAccessDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ContentAccessDecorators.Decorate<IQueryManager>(services, (serviceProvider, inner) => new RestrictedContentQueryManager(
            inner,
            serviceProvider.GetRequiredService<IAuthorizationService>(),
            serviceProvider.GetRequiredService<IHttpContextAccessor>()));
    }
}
