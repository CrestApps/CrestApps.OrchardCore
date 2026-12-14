using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Integrations.Rmm.Navigation;

/// <summary>
/// Adds Settings &gt; Integrations &gt; RMM Connections, RMM Account Mappings and RMM Alerts for people who manage
/// integrations.
/// </summary>
public sealed class RmmAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RmmAdminMenu(IStringLocalizer<RmmAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Settings"], settings => settings
                .Add(S["Integrations"], S["Integrations"].PrefixPosition(), integrations => integrations
                    .Id("integrations")
                    .Add(S["RMM Connections"], S["RMM Connections"].PrefixPosition(), item => item
                        .Id("rmmConnections")
                        .Action("Index", "RmmConnections", RmmConstants.Features.Rmm)
                        .Permission(RmmPermissions.ManageIntegrations)
                        .LocalNav())
                    .Add(S["RMM Account Mappings"], S["RMM Account Mappings"].PrefixPosition(), item => item
                        .Id("rmmAccountMappings")
                        .Action("Index", "RmmAccountMappings", RmmConstants.Features.Rmm)
                        .Permission(RmmPermissions.ManageIntegrations)
                        .LocalNav())
                    .Add(S["RMM Alerts"], S["RMM Alerts"].PrefixPosition(), item => item
                        .Id("rmmAlerts")
                        .Action("Index", "RmmAlerts", RmmConstants.Features.Rmm)
                        .Permission(RmmPermissions.ManageIntegrations)
                        .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
