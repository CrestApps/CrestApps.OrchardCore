using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Lets someone choose the pictures of a starter design from the media library, and says when one isn't there.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Media)]
public sealed class MediaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IStarterDesignPictures, StarterDesignPictures>();
}
