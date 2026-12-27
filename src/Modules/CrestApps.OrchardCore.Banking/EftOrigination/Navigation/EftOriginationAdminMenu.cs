using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Navigation;

/// <summary>
/// Adds Banking &gt; EFT originators.
/// </summary>
public sealed class EftOriginationAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftOriginationAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftOriginationAdminMenu(IStringLocalizer<EftOriginationAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Banking"], S["Banking"].PrefixPosition("6"), banking => banking
                .Id(BankingConstants.AdminMenuId)
                .Add(S["EFT originators"], S["EFT originators"].PrefixPosition("63"), originators => originators
                    .Id("eftOriginators")
                    .Action("Index", "EftOriginators", BankingConstants.Features.Banking)
                    .Permission(EftOriginationPermissions.ManageEftOriginators)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
