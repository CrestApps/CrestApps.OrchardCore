using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.FollowUps.Navigation;

/// <summary>
/// Adds Content &gt; Follow-ups, the list of follow-ups, and Settings &gt; Follow-ups.
/// </summary>
public sealed class FollowUpsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpsAdminMenu(IStringLocalizer<FollowUpsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Content"], content => content
                .Add(S["Follow-ups"], S["Follow-ups"].PrefixPosition(), followUps => followUps
                    .Id("followUps")
                    .Action("Index", "FollowUps", FollowUpsConstants.Features.FollowUps)
                    .Permission(FollowUpsPermissions.ViewFollowUps)
                    .LocalNav()))
            .Add(S["Settings"], settings => settings
                .Add(S["Follow-ups"], S["Follow-ups"].PrefixPosition(), followUps => followUps
                    .Id("followUpSettings")
                    .Action("Index", "Admin", new RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", FollowUpsConstants.SettingsGroupId } })
                    .Permission(FollowUpsPermissions.ManageFollowUpSettings)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
