using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Assets.Navigation;

/// <summary>
/// Adds Software Licenses to the Assets menu.
/// </summary>
public sealed class SoftwareLicensesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicensesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicensesAdminMenu(IStringLocalizer<SoftwareLicensesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Assets"], assets => assets
            .Add(S["Software licenses"], S["Software licenses"].PrefixPosition("15"), licenses => licenses
                .Id("softwareLicenses")
                .Action("Index", "SoftwareLicenses", AssetsConstants.Features.Assets)
                .Permission(AssetsPermissions.ViewAssets)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
