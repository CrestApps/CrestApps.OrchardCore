using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Navigation;

/// <summary>
/// Adds Banking &gt; ACH files, ACH returns and ACH originators, and Settings &gt; Banking.
/// </summary>
public sealed class AchOriginationAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchOriginationAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchOriginationAdminMenu(IStringLocalizer<AchOriginationAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Banking"], S["Banking"].PrefixPosition("6"), banking => banking
                .Id(BankingConstants.AdminMenuId)
                .Add(S["ACH files"], S["ACH files"].PrefixPosition("60"), files => files
                    .Id("achFiles")
                    .Action("Index", "AchFiles", BankingConstants.Features.Banking)
                    .Permission(AchOriginationPermissions.ViewAchFiles)
                    .LocalNav())
                .Add(S["ACH returns"], S["ACH returns"].PrefixPosition("61"), returns => returns
                    .Id("achReturns")
                    .Action("Index", "AchReturns", BankingConstants.Features.Banking)
                    .Permission(AchOriginationPermissions.ViewAchFiles)
                    .LocalNav())
                .Add(S["ACH originators"], S["ACH originators"].PrefixPosition("62"), originators => originators
                    .Id("achOriginators")
                    .Action("Index", "AchOriginators", BankingConstants.Features.Banking)
                    .Permission(AchOriginationPermissions.ManageAchOriginators)
                    .LocalNav()))
            .Add(S["Settings"], settings => settings
                .Add(S["Banking"], S["Banking"].PrefixPosition(), banking => banking
                    .Id("bankingSettings")
                    .Action("Index", "Admin", new RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", AchOriginationConstants.SettingsGroupId } })
                    .Permission(AchOriginationPermissions.ManageAchOriginators)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
