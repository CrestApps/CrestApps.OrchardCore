using CrestApps.OrchardCore.ProfessionalServices.Portal.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// Registers the sections of the portal page.
/// </summary>
public static class ProfessionalServicesPortalServiceCollectionExtensions
{
    /// <summary>
    /// Adds a section to the portal page: a page the account menu (<c>/account</c>) already lists. The tile takes the
    /// menu item's title, icon and link, and shows only when the menu has the item for the viewer.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The section's name.</param>
    /// <param name="menuItemId">The id of the page's item in the account menu.</param>
    /// <param name="description">What it is for.</param>
    /// <param name="position">Its position in the portal.</param>
    /// <param name="administratorsOnly">Whether only an account's portal administrators see it.</param>
    /// <param name="title">Its title, or <see langword="null"/> for the menu item's.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddProfessionalServicesPortalSection(this IServiceCollection services, string name, string menuItemId, LocalizationSource description, double position, bool administratorsOnly = false, LocalizationSource title = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(menuItemId);

        return services.Configure<ProfessionalServicesPortalOptions>(options => options.Sections[name] = new ProfessionalServicesPortalSection
        {
            Name = name,
            MenuItemId = menuItemId,
            Title = title,
            Description = description,
            Position = position,
            AdministratorsOnly = administratorsOnly,
        });
    }

    /// <summary>
    /// Adds a section to the portal page for a page no other module lists in the account menu: the portal adds the page to
    /// the menu, and the section shows it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The section's name.</param>
    /// <param name="title">Its title.</param>
    /// <param name="description">What it is for.</param>
    /// <param name="icon">Its icon's Font Awesome classes.</param>
    /// <param name="url">The page it leads to, application-relative.</param>
    /// <param name="position">Its position in the portal.</param>
    /// <param name="accountMenuPosition">Its position in the account menu.</param>
    /// <param name="administratorsOnly">Whether only an account's portal administrators see it, in both places.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddProfessionalServicesPortalPage(this IServiceCollection services, string name, LocalizationSource title, LocalizationSource description, string icon, string url, double position, string accountMenuPosition, bool administratorsOnly = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return services.Configure<ProfessionalServicesPortalOptions>(options => options.Sections[name] = new ProfessionalServicesPortalSection
        {
            Name = name,
            MenuItemId = ProfessionalServicesPortalConstants.AccountMenuItems.PagePrefix + name,
            Title = title,
            Description = description,
            Icon = icon,
            Url = url,
            Position = position,
            AdministratorsOnly = administratorsOnly,
            AccountMenuPosition = accountMenuPosition,
        });
    }
}
