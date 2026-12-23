using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Theming.Navigation;

/// <summary>
/// Leads from the logo and site name settings back to Design › Themes, where the button that opens them is. They have no
/// entry of their own in the admin menu, and Orchard Core renders their page.
/// </summary>
internal sealed class ThemesBreadcrumbProvider : IBreadcrumbProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemesBreadcrumbProvider"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemesBreadcrumbProvider(IStringLocalizer<ThemesBreadcrumbProvider> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public ValueTask BuildBreadcrumbAsync(BreadcrumbContext context)
    {
        var groupId = context.ViewContext.RouteData.Values["groupId"]?.ToString();

        if (context.Name == "GeneralSettings" && string.Equals(groupId, ThemingConstants.BrandingSettingsGroupId, StringComparison.OrdinalIgnoreCase))
        {
            context.Items.Add(new BreadcrumbItem
            {
                Id = "Themes",
                Text = S["Themes"],
                PermissionName = "ApplyTheme",
                RouteValues = new()
                {
                    { "area", OrchardCoreFeatureIds.Themes },
                    { "controller", "Admin" },
                    { "action", "Index" },
                },
            });
        }

        return ValueTask.CompletedTask;
    }
}
