using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What applying a starter design does, worked out before anything is changed.
/// </summary>
public sealed class ThemeStarterDesignPlan
{
    /// <summary>
    /// Gets or sets the design, or <see langword="null"/> when there is none by the name.
    /// </summary>
    public ThemeStarterDesign Design { get; set; }

    /// <summary>
    /// Gets or sets the profile it is applied to, or <see langword="null"/> for one that is added.
    /// </summary>
    public ThemeProfile Profile { get; set; }

    /// <summary>
    /// Gets or sets the values as they are used: with the defaults, the corrected colors and the chosen sections.
    /// </summary>
    public ThemeStarterDesignSettings Settings { get; set; } = new();

    /// <summary>
    /// Gets or sets why it can't be applied.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets which of the <see cref="Errors"/> are about one value, for a form to show them there.
    /// </summary>
    public IReadOnlyList<ThemeStarterDesignError> ValueErrors { get; set; } = [];

    /// <summary>
    /// Gets or sets what the person should know, such as a color that was corrected.
    /// </summary>
    public IReadOnlyList<string> Notes { get; set; } = [];

    /// <summary>
    /// Gets or sets what happens to the items of the profile.
    /// </summary>
    public IReadOnlyList<ThemeProfileChange> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of items in the design's way that it didn't make, or that someone changed since.
    /// <see cref="ThemeStarterDesignRequest.ReplaceExisting"/> says what happens to them.
    /// </summary>
    public IReadOnlyList<string> InTheWay { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the site's own templates for one content type or menu that the design would take the place of,
    /// with what they show besides the content. <see cref="ThemeStarterDesignRequest.KeepSiteTemplates"/> says what happens to them.
    /// </summary>
    public IReadOnlyList<string> SiteTemplates { get; set; } = [];

    /// <summary>
    /// Gets or sets whether <see cref="SiteTemplates"/> are kept, or <see langword="null"/> when nobody said for all of them.
    /// </summary>
    public bool? KeepsSiteTemplates { get; set; }

    /// <summary>
    /// Gets or sets the names of the site's own templates the design can't do without taking the place of, such as the layout.
    /// </summary>
    public IReadOnlyList<string> ReplacedSiteTemplates { get; set; } = [];
}
