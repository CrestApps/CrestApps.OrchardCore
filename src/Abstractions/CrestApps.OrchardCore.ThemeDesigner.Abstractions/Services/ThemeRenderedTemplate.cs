namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A template that rendered part of a previewed page: the name a template must take to replace it, and where the one
/// used comes from.
/// </summary>
public sealed class ThemeRenderedTemplate
{
    /// <summary>
    /// The <see cref="Source"/> of a template of the profile.
    /// </summary>
    public const string ProfileSource = "template of the profile";

    /// <summary>
    /// The <see cref="Source"/> of a template the site has of its own.
    /// </summary>
    public const string SiteSource = "template of the site";

    /// <summary>
    /// Gets or sets the number that marks what this template drew in <see cref="ThemePagePreview.BodyMarkup"/>: 3 for what
    /// is between <c>&lt;!--3--&gt;</c> and <c>&lt;!--/3--&gt;</c>.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets the shape type or alternate whose template was used, such as <c>Content__Blog</c>. A template with
    /// this name replaces it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where the template comes from: the theme's or a module's file (such as
    /// <c>Areas/TheBlogTheme/Views/Content-Blog.liquid</c>), <c>template of the site</c>, <c>template of the profile</c>, or
    /// the method that draws it.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets whether code draws it, such as a pager, and not a template file. A template with its name replaces it
    /// too, but there is no source to start from.
    /// </summary>
    public bool IsDrawnByCode { get; set; }

    /// <summary>
    /// Gets or sets the more specific names that would replace it for this content only, such as
    /// <c>Content__Alias__home</c>, most specific first.
    /// </summary>
    public IReadOnlyList<string> MoreSpecificNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of what a template can read from <c>Model</c>, when code draws it. A template file shows what
    /// it reads itself.
    /// </summary>
    public IReadOnlyList<string> ModelProperties { get; set; } = [];

    /// <summary>
    /// Gets or sets the templates that wrap its output, the inner one first. A template with the name of one replaces it.
    /// </summary>
    public IReadOnlyList<ThemeRenderedWrapper> Wrappers { get; set; } = [];

    /// <summary>
    /// Gets or sets where on the page its output went.
    /// </summary>
    public ThemeRenderedPlace Place { get; set; }
}
