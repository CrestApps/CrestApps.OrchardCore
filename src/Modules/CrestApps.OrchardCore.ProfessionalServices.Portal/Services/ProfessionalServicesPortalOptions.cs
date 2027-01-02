using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// The sections of the portal page.
/// </summary>
public sealed class ProfessionalServicesPortalOptions
{
    /// <summary>
    /// Gets the sections, by name.
    /// </summary>
    public Dictionary<string, ProfessionalServicesPortalSection> Sections { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the tiles of the portal page, in order: the sections the viewer may see whose page is in their account menu.
    /// </summary>
    /// <param name="accountMenu">The account menu, as built for the viewer.</param>
    /// <param name="isAdministrator">Whether the viewer administers their account.</param>
    /// <returns>The tiles.</returns>
    public IReadOnlyList<ProfessionalServicesPortalTile> CreateTiles(IEnumerable<MenuItem> accountMenu, bool isAdministrator)
    {
        ArgumentNullException.ThrowIfNull(accountMenu);

        var items = accountMenu
            .Where(item => !string.IsNullOrEmpty(item.Id) && !string.IsNullOrEmpty(item.Href))
            .ToLookup(item => item.Id, StringComparer.Ordinal);

        return
        [
            .. Sections.Values
                .Where(section => (!section.AdministratorsOnly || isAdministrator) && items.Contains(section.MenuItemId))
                .OrderBy(section => section.Position)
                .Select(section => new ProfessionalServicesPortalTile(section, items[section.MenuItemId].First())),
        ];
    }
}
