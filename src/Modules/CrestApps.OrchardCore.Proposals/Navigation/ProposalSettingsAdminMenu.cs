using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Proposals.Navigation;

/// <summary>
/// Adds the proposal settings to the admin menu.
/// </summary>
public sealed class ProposalSettingsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", ProposalsConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalSettingsAdminMenu"/> class.
    /// </summary>
    public ProposalSettingsAdminMenu(IStringLocalizer<ProposalSettingsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Settings"], settings => settings
                .Add(S["Proposals"], S["Proposals"].PrefixPosition(), proposals => proposals
                    .Id("proposalSettings")
                    .Action("Index", "Admin", _settingsRouteValues)
                    .Permission(ProposalsPermissions.ManageProposalSettings)
                    .LocalNav()
                )
            );

        return ValueTask.CompletedTask;
    }
}
