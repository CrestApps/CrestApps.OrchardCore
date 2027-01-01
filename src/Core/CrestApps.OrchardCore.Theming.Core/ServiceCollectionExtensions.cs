using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Theming.Core;

/// <summary>
/// Provides extension methods for service collection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the catalog of color schemes, and the services a theme reads its scheme, logo and site name from.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddThemingCore(this IServiceCollection services)
    {
        services.AddCatalogs();

        services.AddScoped<ThemeSchemeCatalog>();
        services.AddScoped<INamedCatalog<ThemeScheme>>(provider => provider.GetRequiredService<ThemeSchemeCatalog>());
        services.AddScoped<ICatalog<ThemeScheme>>(provider => provider.GetRequiredService<ThemeSchemeCatalog>());

        services.AddScoped<ThemeSchemeService>();
        services.AddScoped<IThemeSchemeService>(provider => provider.GetRequiredService<ThemeSchemeService>());
        services.AddScoped<IThemeBrandingService, ThemeBrandingService>();
        services.AddScoped<ThemeLogoStore>();

        return services;
    }
}
