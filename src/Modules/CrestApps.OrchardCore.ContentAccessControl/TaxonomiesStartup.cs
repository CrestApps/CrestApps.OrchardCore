using CrestApps.OrchardCore.ContentAccessControl.Taxonomies;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Taxonomies.Core;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Keeps a taxonomy term page's items to what the reader may open, in the query.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Taxonomies)]
public sealed class TaxonomiesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentsTaxonomyListFilter, ContentAccessTaxonomyListFilter>();
    }
}
