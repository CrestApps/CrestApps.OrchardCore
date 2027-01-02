using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Adds the possible stops to the admin menu.
/// </summary>
internal sealed class StopRequestsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public StopRequestsAdminMenu(IStringLocalizer<StopRequestsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Interaction center"], "80", interactionCenter => interactionCenter
                .AddClass("interaction-center")
                .Id("interactionCenter")
                .Add(S["Possible stops"], S["Possible stops"].PrefixPosition(), stops => stops
                    .AddClass("stop-requests")
                    .Id("stopRequests")
                    .Action("Index", "StopRequests", new { area = ConsentConstants.Features.Consent })
                    .Permission(ConsentPermissions.ViewConsentGrants)
                    .LocalNav()
                ),
                priority: 1);

        return ValueTask.CompletedTask;
    }
}
