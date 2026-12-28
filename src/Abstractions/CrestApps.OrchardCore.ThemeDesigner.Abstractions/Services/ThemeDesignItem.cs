using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A front-end template, admin template or site resource: what is live by its name, wherever it was added, and what the
/// user's draft does to it.
/// </summary>
public sealed class ThemeDesignItem
{
    /// <summary>
    /// Gets or sets what the item is.
    /// </summary>
    public ThemeDesignChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the type the list is filtered by.
    /// </summary>
    public ThemeDesignItemType Type { get; set; }

    /// <summary>
    /// Gets or sets the template or resource name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the item is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether something is live by this name.
    /// </summary>
    public bool IsLive { get; set; }

    /// <summary>
    /// Gets or sets the site resource the row describes, the draft's when the draft adds or changes it, or
    /// <see langword="null"/> for a template.
    /// </summary>
    public SiteResource Resource { get; set; }

    /// <summary>
    /// Gets or sets why the live item changes nothing.
    /// </summary>
    public ThemeDesignItemNotice Notice { get; set; }

    /// <summary>
    /// Gets or sets what publishing the draft does to the item, or <see langword="null"/> when the draft leaves it alone.
    /// </summary>
    public ThemeDesignChangeStatus? DraftStatus { get; set; }

    /// <summary>
    /// Gets or sets whether the live version changed after the draft change was started.
    /// </summary>
    public bool HasConflict { get; set; }

    /// <summary>
    /// Gets or sets whether the user may still change items of this kind. An item of their own draft is listed even when
    /// they no longer may, so they can drop it.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets the UTC time of the draft change, or of the last change to a live site resource, when it is known.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the key of the item, such as <c>SiteTemplate:Layout</c>.
    /// </summary>
    public string Key => ThemeDesignChange.GetKey(Kind, Name);
}
