namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A page of the site as the signed-in designer sees it.
/// </summary>
public sealed class ThemePagePreview
{
    /// <summary>
    /// Gets or sets the path that was rendered, such as <c>/</c> or <c>/blog/my-post</c>.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    /// Gets or sets the HTTP status code of the page.
    /// </summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// Gets or sets where the page redirected to, when it did.
    /// </summary>
    public string RedirectedTo { get; set; }

    /// <summary>
    /// Gets or sets the page title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the error the page failed with, when it failed.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the name of the profile the page was rendered with: the one the designer previews, else the published
    /// one, or <see langword="null"/> when there is neither.
    /// </summary>
    public string Profile { get; set; }

    /// <summary>
    /// Gets or sets whether that is a preview, which only the designer sees.
    /// </summary>
    public bool IsPreview { get; set; }

    /// <summary>
    /// Gets or sets the addresses of the stylesheets the page loads, in order.
    /// </summary>
    public IReadOnlyList<string> Stylesheets { get; set; } = [];

    /// <summary>
    /// Gets or sets the stylesheets the page loads, in order, with their size and whether they are the site's own
    /// resources, so a designer sees how much of the page's styling still comes from the theme.
    /// </summary>
    public IReadOnlyList<ThemePageStylesheet> StylesheetSizes { get; set; } = [];

    /// <summary>
    /// Gets or sets the addresses of the scripts the page loads, in order.
    /// </summary>
    public IReadOnlyList<string> Scripts { get; set; } = [];

    /// <summary>
    /// Gets or sets every template that rendered the page, outer parts first: the name a template must take to replace
    /// each part, the file, template or code used now, and the number that marks its part in <see cref="BodyMarkup"/>.
    /// </summary>
    public IReadOnlyList<ThemeRenderedTemplate> RenderedTemplates { get; set; } = [];

    /// <summary>
    /// Gets or sets the whole markup of the page's body, without scripts, styles and extra white space. What a template
    /// drew is between two comments with its <see cref="ThemeRenderedTemplate.Id"/>: <c>&lt;!--3--&gt;</c> and
    /// <c>&lt;!--/3--&gt;</c>.
    /// </summary>
    public string BodyMarkup { get; set; }
}
