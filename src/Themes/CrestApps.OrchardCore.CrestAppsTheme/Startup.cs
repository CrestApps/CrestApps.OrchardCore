using CrestApps.OrchardCore.CrestAppsTheme.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.CrestAppsTheme;

/// <summary>
/// Registers the light, dark and color scheme menu of the theme's header.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDisplayDriver<Navbar, ToggleThemeNavbarDisplayDriver>();
}
