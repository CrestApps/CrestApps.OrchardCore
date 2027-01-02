using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Shows previews with the changes that wait in the draft of a menu.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Menu)]
public sealed class MenuStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddShapeTableProvider<ThemeWaitingMenuShapes>();
}
