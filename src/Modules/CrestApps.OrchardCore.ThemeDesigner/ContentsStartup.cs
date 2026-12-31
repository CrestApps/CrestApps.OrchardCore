using CrestApps.OrchardCore.ThemeDesigner.Liquid;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Lets the templates of a starter design show the site's content, whatever its types are called.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ThemeWaitingListItems>();
        services.AddScoped<ContentCardReader>();
        services.AddScoped<IStarterDesignSectionSource, StarterDesignSectionSource>();
        services.AddLiquidFilter<ContentCardFilter>("content_card");
        services.AddLiquidFilter<ContentCardsFilter>("content_cards");
    }
}
