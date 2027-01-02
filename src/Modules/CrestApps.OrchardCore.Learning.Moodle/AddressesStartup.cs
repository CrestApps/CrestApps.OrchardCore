using CrestApps.OrchardCore.Learning.Moodle.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Registers what answers the old addresses of a Moodle site.
/// </summary>
[Feature(MoodleConstants.AddressesFeature)]
public sealed class AddressesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RouteOptions>(options => options.SetParameterPolicy<MoodleAddressConstraint>(MoodleAddressConstraint.Name));
        services.AddScoped<MoodleAddressSites>();
        services.AddScoped<MoodleAddressResolver>();
    }
}
