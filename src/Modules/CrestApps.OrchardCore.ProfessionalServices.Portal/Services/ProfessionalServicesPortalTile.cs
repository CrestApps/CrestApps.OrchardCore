using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// A tile of the portal page: a section and the account menu's item it shows.
/// </summary>
/// <param name="Section">The section.</param>
/// <param name="Item">The menu item, whose title, icon and link the tile takes.</param>
public sealed record ProfessionalServicesPortalTile(ProfessionalServicesPortalSection Section, MenuItem Item);
