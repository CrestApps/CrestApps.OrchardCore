using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Which starter design to apply, to which profile and with which values.
/// </summary>
public sealed class ThemeStarterDesignRequest
{
    /// <summary>
    /// Gets or sets the name of the design.
    /// </summary>
    public string DesignName { get; set; }

    /// <summary>
    /// Gets or sets the profile it is applied to, or nothing to add one.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile that is added.
    /// </summary>
    public string NewProfileName { get; set; }

    /// <summary>
    /// Gets or sets what the profile that is added is for.
    /// </summary>
    public string NewProfileDescription { get; set; }

    /// <summary>
    /// Gets or sets the values.
    /// </summary>
    public ThemeStarterDesignSettings Settings { get; set; } = new();

    /// <summary>
    /// Gets or sets what happens to an item of the profile that has the name of one of the design's, and that the design
    /// didn't make or someone changed since: <see langword="true"/> replaces it, <see langword="false"/> keeps it.
    /// <see langword="null"/> keeps it when the profile has this design already, and applies nothing when it hasn't.
    /// </summary>
    public bool? ReplaceExisting { get; set; }

    /// <summary>
    /// Gets or sets what happens to the site's own templates for one content type or menu, which would win over the design's
    /// general ones: <see langword="true"/> keeps showing them, <see langword="false"/> has the design take their place.
    /// <see langword="null"/> leaves it as it was when the profile has a design already, and applies nothing when the site has any.
    /// </summary>
    public bool? KeepSiteTemplates { get; set; }

    /// <summary>
    /// Gets or sets whether messages name the parameters, as whoever calls the service knows them. A person who fills in a form
    /// only knows their labels.
    /// </summary>
    public bool NamesParameters { get; set; }
}
