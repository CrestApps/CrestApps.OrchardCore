using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Seo.ViewModels;

/// <summary>
/// The editor of the llms.txt settings.
/// </summary>
public class LlmsTxtSettingsViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether the site serves <c>/llms.txt</c>.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site serves <c>/llms-full.txt</c>.
    /// </summary>
    public bool FullEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site serves the Markdown version of its pages.
    /// </summary>
    public bool MarkdownPagesEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether pages point to their Markdown version.
    /// </summary>
    public bool AdvertiseMarkdown { get; set; }

    /// <summary>
    /// Gets or sets the title of the file.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the summary of the site.
    /// </summary>
    public string Summary { get; set; }

    /// <summary>
    /// Gets or sets the Markdown details written after the summary.
    /// </summary>
    public string Details { get; set; }

    /// <summary>
    /// Gets or sets the title of the key links section.
    /// </summary>
    public string KeyLinksTitle { get; set; }

    /// <summary>
    /// Gets or sets the key links, one per line.
    /// </summary>
    public string KeyLinks { get; set; }

    /// <summary>
    /// Gets or sets the content types listed.
    /// </summary>
    public string[] ContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the content types listed in the optional section.
    /// </summary>
    public string[] OptionalContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets how many items each content type lists.
    /// </summary>
    public int ItemsPerType { get; set; }

    /// <summary>
    /// Gets or sets the most pages written in full.
    /// </summary>
    public int FullMaxItems { get; set; }

    /// <summary>
    /// Gets or sets the largest size of the full file, in kilobytes.
    /// </summary>
    public int FullMaxKilobytes { get; set; }

    /// <summary>
    /// Gets or sets how long the files are cached, in minutes.
    /// </summary>
    public int CacheMinutes { get; set; }

    /// <summary>
    /// Gets or sets the content types that have pages.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> AvailableContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the <c>llms.txt</c> the saved settings produce.
    /// </summary>
    [BindNever]
    public string Preview { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a physical <c>llms.txt</c> file replaces the generated one.
    /// </summary>
    [BindNever]
    public bool FileOverrides { get; set; }
}
