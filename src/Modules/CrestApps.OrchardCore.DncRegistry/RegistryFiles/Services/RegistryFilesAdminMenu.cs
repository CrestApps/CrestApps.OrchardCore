using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// Adds the registry files to the admin menu.
/// </summary>
public sealed class RegistryFilesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFilesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RegistryFilesAdminMenu(IStringLocalizer<RegistryFilesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Interaction center"], "80", interactionCenter => interactionCenter
                .AddClass("interaction-center")
                .Id("interactionCenter")
                .Add(S["DNC registry files"], S["DNC registry files"].PrefixPosition(), files => files
                    .AddClass("dnc-registry-files")
                    .Id("dncRegistryFiles")
                    .Action("Index", "RegistryFiles", new { area = DncRegistryConstants.Features.Area })
                    .Permission(DncRegistryPermissions.ManageDncRegistrySettings)
                    .LocalNav()
                ),
                priority: 1);

        return ValueTask.CompletedTask;
    }
}
