using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.SiteLimits.Navigation;

/// <summary>
/// Adds Settings &gt; Plan and usage.
/// </summary>
public sealed class SiteLimitsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteLimitsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteLimitsAdminMenu(IStringLocalizer<SiteLimitsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["Plan and usage"], S["Plan and usage"].PrefixPosition(), usage => usage
                .Id("planAndUsage")
                .Action("Index", "PlanAndUsage", SiteLimitsConstants.Feature)
                .Permission(SiteLimitsPermissions.ViewPlanAndUsage)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
