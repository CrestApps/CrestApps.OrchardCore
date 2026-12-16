using CrestApps.OrchardCore.ContentAccessControl.Shapes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Keeps Orchard Core's <c>ContentItem</c> shape from rendering, by its handle, a restricted item the reader may not open.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsShapesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IShapeDisplayEvents, RestrictedContentItemShapeEvents>();
    }
}
