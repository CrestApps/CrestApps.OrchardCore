using CrestApps.OrchardCore.SiteBackups.Drivers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.SiteBackups.Navigation;

/// <summary>
/// Adds the settings of site backups to the admin menu.
/// </summary>
internal sealed class SiteBackupsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settings = new()
    {
        ["area"] = "OrchardCore.Settings",
        ["groupId"] = SiteBackupSettingsDisplayDriver.GroupId,
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteBackupsAdminMenu(IStringLocalizer<SiteBackupsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["Site backups"], S["Site backups"].PrefixPosition(), backups => backups
                .Id("siteBackups")
                .Action("Index", "Admin", _settings)
                .Permission(SiteBackupsPermissions.ManageSiteBackups)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
