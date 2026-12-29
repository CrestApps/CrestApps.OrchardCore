using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// An item of a profile, or one the site has of its own underneath, as the profile's page lists it.
/// </summary>
public sealed class ThemeProfileItemRow
{
    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the item: the profile's, or the site's own when the profile doesn't have it.
    /// </summary>
    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the kind of the item, or <see langword="null"/> when the feature that brings it is off.
    /// </summary>
    public ThemeProfileItemSource Source { get; set; }

    /// <summary>
    /// Gets or sets whether the profile has the item. Otherwise the site has it of its own, made outside the profiles.
    /// </summary>
    public bool IsInProfile { get; set; }

    /// <summary>
    /// Gets or sets whether the site has one of its own by this name, whether or not the profile replaces it.
    /// </summary>
    public bool IsOnSite { get; set; }

    /// <summary>
    /// Gets or sets how the item differs from the last time its profile was published, or <see langword="null"/> when it
    /// doesn't or the profile was never published.
    /// </summary>
    public ThemeDesignChangeStatus? Status { get; set; }

    /// <summary>
    /// Gets whether the profile had the item and has it no more. The row then shows it as it was last saved.
    /// </summary>
    public bool IsTakenOut => !IsInProfile && !IsOnSite;

    /// <summary>
    /// Gets or sets why no page gets the item, if so.
    /// </summary>
    public ThemeDesignItemNotice Notice { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change the item.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether the user may take the item out of the profile. That is also so for an item whose feature is
    /// off, when the user may do everything: nothing else can be done with it.
    /// </summary>
    public bool CanTakeOut { get; set; }

    /// <summary>
    /// Gets or sets the place of the row among those of its kind. Rows with the same one are listed by name.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets the local address the row's actions lead back to, or <see langword="null"/> for the page of the
    /// profile.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets what identifies the row when several are chosen.
    /// </summary>
    public string Key => IsInProfile ? Item.ItemId : ThemeProfileContent.GetKey(Item.Kind, Item.Name);
}
