using CrestApps.OrchardCore.ContentAccessControl.Indexing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Indexing;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Adds the roles of a restricted content item to its search document.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Indexing)]
public sealed class IndexingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IDocumentIndexHandler, ContentAccessIndexHandler>();
    }
}
