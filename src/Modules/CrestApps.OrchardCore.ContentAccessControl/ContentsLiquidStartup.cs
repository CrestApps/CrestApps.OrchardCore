using CrestApps.OrchardCore.ContentAccessControl.Liquid;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Replaces the <c>content_item_id</c> Liquid filter the Contents feature registers with one that leaves out the items
/// the reader may not view, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsLiquidStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ContentAccessDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddLiquidFilter<ContentAccessContentItemFilter>(ContentAccessContentItemFilter.Name);
    }
}
