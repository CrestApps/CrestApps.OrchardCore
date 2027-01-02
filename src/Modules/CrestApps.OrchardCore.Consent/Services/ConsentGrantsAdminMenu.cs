using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Adds <b>Consents</b> to the Interaction center menu, beside the do-not-call lists.
/// </summary>
internal sealed class ConsentGrantsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public ConsentGrantsAdminMenu(IStringLocalizer<ConsentGrantsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Interaction center"], "80", interactionCenter => interactionCenter
                .AddClass("interaction-center")
                .Id("interactionCenter")
                .Add(S["Consents"], S["Consents"].PrefixPosition(), consents => consents
                    .AddClass("consent-grants")
                    .Id("consentGrants")
                    .Action("Index", "ConsentGrants", new { area = ConsentConstants.Features.Consent })
                    .Permission(ConsentPermissions.ViewConsentGrants)
                    .LocalNav()
                ),
                priority: 1);

        return ValueTask.CompletedTask;
    }
}
