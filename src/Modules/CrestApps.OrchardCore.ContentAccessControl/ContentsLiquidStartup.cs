using CrestApps.OrchardCore.ContentAccessControl.Liquid;
using CrestApps.OrchardCore.Core;
using Fluid;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Replaces the <c>content_item_id</c> Liquid filter and the <c>Content.ContentItemId</c> and
/// <c>Content.ContentItemVersionId</c> members the Contents feature registers with ones that leave out the restricted
/// items the reader may not open, so it runs after the other startups.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsLiquidStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddLiquidFilter<ContentAccessContentItemFilter>(ContentAccessContentItemFilter.Name);
        services.Configure<TemplateOptionsBuilder>(options => options.ConfigureMemberAccess(ContentAccessLiquidAccessors.Register));
    }
}
