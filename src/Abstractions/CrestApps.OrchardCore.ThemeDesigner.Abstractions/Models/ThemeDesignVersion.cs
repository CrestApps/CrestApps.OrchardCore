using CrestApps.OrchardCore.SiteResources.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// One version of a front-end template, an admin template or a site resource that was live, kept so it can be
/// restored. "Nothing was there" is a version too.
/// </summary>
public sealed class ThemeDesignVersion
{
    /// <summary>
    /// Gets or sets the identifier of the version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets what the version is of.
    /// </summary>
    public ThemeDesignChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the template or resource name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether nothing was live by this name, so the theme's own file was used.
    /// </summary>
    public bool Removed { get; set; }

    /// <summary>
    /// Gets or sets the Liquid of a template.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets what a template is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the site resource, without the served copy that is worked out from it.
    /// </summary>
    public SiteResource Resource { get; set; }

    /// <summary>
    /// Gets or sets the fingerprint of the version, which tells whether the live item is still this version.
    /// </summary>
    public string Fingerprint { get; set; }

    /// <summary>
    /// Gets or sets how the version came to be live.
    /// </summary>
    public ThemeDesignVersionSource Source { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the version was recorded.
    /// </summary>
    public DateTime RecordedUtc { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the user who made the version live, or <see langword="null"/> when that is not
    /// known.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who made the version live, or <see langword="null"/> when that is not known.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets the source text of the version: a template's Liquid, or a site resource's CSS or JavaScript.
    /// </summary>
    public string GetText()
        => Kind == ThemeDesignChangeKind.SiteResource ? Resource?.Content : Content;
}
