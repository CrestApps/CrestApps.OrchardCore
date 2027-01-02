using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal.Services;

/// <summary>
/// A section of the portal page: the item of the account menu (<c>/account</c>) it shows, what it is for and who sees it.
/// Registered with <see cref="ProfessionalServicesPortalServiceCollectionExtensions.AddProfessionalServicesPortalSection"/>, or with
/// <see cref="ProfessionalServicesPortalServiceCollectionExtensions.AddProfessionalServicesPortalPage"/> for a page only the portal puts in that menu.
/// </summary>
public sealed class ProfessionalServicesPortalSection
{
    /// <summary>
    /// Gets or sets the section's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the id of the account menu's item the section shows.
    /// </summary>
    public string MenuItemId { get; set; }

    /// <summary>
    /// Gets or sets the section's title, or <see langword="null"/> for the menu item's.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Title { get; set; }

    /// <summary>
    /// Gets or sets what the section is for.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Description { get; set; }

    /// <summary>
    /// Gets or sets whether only an account's portal administrators see it.
    /// </summary>
    public bool AdministratorsOnly { get; set; }

    /// <summary>
    /// Gets or sets its position in the portal.
    /// </summary>
    public double Position { get; set; }

    /// <summary>
    /// Gets or sets the position in the account menu the portal adds the page at, or <see langword="null"/> when the module
    /// that owns the page adds it there.
    /// </summary>
    public string AccountMenuPosition { get; set; }

    /// <summary>
    /// Gets or sets the Font Awesome classes of the menu item, for a page the portal adds.
    /// </summary>
    public string Icon { get; set; }

    /// <summary>
    /// Gets or sets where the menu item leads, application-relative (<c>~/...</c>), for a page the portal adds.
    /// </summary>
    public string Url { get; set; }
}
