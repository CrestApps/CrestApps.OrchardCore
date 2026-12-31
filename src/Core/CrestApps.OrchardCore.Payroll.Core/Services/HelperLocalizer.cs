using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The localizer of a static helper. Its texts are translated under its own name, so its caller's localizer doesn't find
/// them.
/// </summary>
internal static class HelperLocalizer
{
    /// <summary>
    /// Gets the localizer of a helper.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="helper">The helper.</param>
    /// <param name="caller">The caller's localizer, used when the site has no localizer factory.</param>
    /// <returns>The localizer.</returns>
    public static IStringLocalizer Of(IServiceProvider services, Type helper, IStringLocalizer caller)
        => services.GetService<IStringLocalizerFactory>()?.Create(helper) ?? caller;
}
