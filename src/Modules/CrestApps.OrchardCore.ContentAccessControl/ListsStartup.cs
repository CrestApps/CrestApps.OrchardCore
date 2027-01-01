using CrestApps.OrchardCore.ContentAccessControl.Lists;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Liquid;
using OrchardCore.Lists.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Keeps a list part's published items, and the <c>list_items</c> and <c>list_count</c> Liquid filters, to what the
/// reader may open, in the query. It wraps the container service and replaces the filters the Lists feature
/// registers, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Lists)]
public sealed class ListsStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<IContainerService>(services, (serviceProvider, inner) => new ContentAccessContainerService(
            inner,
            serviceProvider.GetRequiredService<global::YesSql.ISession>(),
            serviceProvider.GetRequiredService<IContentManager>(),
            serviceProvider.GetRequiredService<IContentAccessQueryFilter>()));

        services.AddLiquidFilter<ContentAccessListItemsFilter>(ContentAccessListItemsFilter.Name);
        services.AddLiquidFilter<ContentAccessListCountFilter>(ContentAccessListCountFilter.Name);
    }
}
