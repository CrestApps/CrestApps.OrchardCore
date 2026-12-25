using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Rates.Navigation;

/// <summary>
/// Adds Rates (work roles, rate cards and the rate preview) to the Content menu.
/// </summary>
public sealed class RatesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RatesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RatesAdminMenu(IStringLocalizer<RatesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Rates are shared business records several modules read (time, billing, estimates, projects), so they sit under
        // Content beside Agreements, rather than in a menu of their own. The id and position are Orchard's Contents
        // menu's, so the items merge with it; without the Contents feature, this module's NavigationItemText-content.Id
        // view gives the menu Orchard's icon.
        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["Rates"], S["Rates"].PrefixPosition(), rates => rates
                .Id("rates")
                .Add(S["Rate cards"], S["Rate cards"].PrefixPosition(), cards => cards
                    .Id("rateCards")
                    .Action("Index", "RateCards", RatesConstants.Features.Rates)
                    .Permission(RatesPermissions.ManageRates)
                    .LocalNav())
                .Add(S["Rate preview"], S["Rate preview"].PrefixPosition(), preview => preview
                    .Id("ratePreview")
                    .Action("Index", "RatePreview", RatesConstants.Features.Rates)
                    .Permission(RatesPermissions.ViewBillRates)
                    .LocalNav())
                .Add(S["Work roles"], S["Work roles"].PrefixPosition(), roles => roles
                    .Id("workRoles")
                    .Action("Index", "WorkRoles", RatesConstants.Features.Rates)
                    .Permission(RatesPermissions.ManageRates)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
