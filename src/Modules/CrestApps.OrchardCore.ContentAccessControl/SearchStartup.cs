using CrestApps.OrchardCore.ContentAccessControl.Search;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Search.Abstractions;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Takes restricted content items out of search results for searchers outside their roles. It wraps every search
/// provider's search service (Lucene, Elasticsearch, Azure AI Search), so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Search)]
public sealed class SearchStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<ContentAccessSearchOptions>, ContentAccessSearchOptionsConfiguration>();

        ServiceDecorators.Decorate<ISearchService>(services, (serviceProvider, inner) => new RestrictedContentSearchService(
            inner,
            serviceProvider.GetRequiredService<IContentManager>(),
            serviceProvider.GetRequiredService<IAuthorizationService>(),
            serviceProvider.GetRequiredService<IHttpContextAccessor>(),
            serviceProvider.GetRequiredService<IContentAccessQueryFilter>(),
            serviceProvider.GetRequiredService<IOptions<ContentAccessSearchOptions>>().Value.MaxScannedHits));
    }
}
