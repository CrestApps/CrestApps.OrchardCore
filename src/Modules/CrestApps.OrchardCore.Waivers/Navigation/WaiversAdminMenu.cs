using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Waivers.Navigation;

/// <summary>
/// Adds Waivers and Signed Waivers to the Content menu.
/// </summary>
public sealed class WaiversAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WaiversAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WaiversAdminMenu(IStringLocalizer<WaiversAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Waivers are shared records several modules gate on (registrations, check-ins), so they sit under Content, like
        // Agreements and Teams. The id and position are Orchard's Contents menu's, so the items merge with it; without the
        // Contents feature, this module's NavigationItemText-content.Id view gives the menu Orchard's icon.
        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["Waivers"], S["Waivers"].PrefixPosition(), waivers => waivers
                .Id("waivers")
                .Action("Index", "Waivers", WaiversConstants.Features.Waivers)
                .Permission(WaiversPermissions.ManageWaivers)
                .LocalNav())
            .Add(S["Signed Waivers"], S["Signed Waivers"].PrefixPosition(), signatures => signatures
                .Id("signedWaivers")
                .Action("Index", "WaiverSignatures", WaiversConstants.Features.Waivers)
                .Permission(WaiversPermissions.ViewWaiverSignatures)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
