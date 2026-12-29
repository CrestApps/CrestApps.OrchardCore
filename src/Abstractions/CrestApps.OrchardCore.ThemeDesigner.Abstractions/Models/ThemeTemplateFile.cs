namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// The theme or module file a template was started from, as Orchard Core records it for a cloned template. It tells later
/// whether that file changed since, for example when the theme was updated.
/// </summary>
public sealed class ThemeTemplateFile
{
    /// <summary>
    /// Gets or sets the identifier of the theme or module the file belongs to, such as <c>TheBlogTheme</c>.
    /// </summary>
    public string ExtensionId { get; set; }

    /// <summary>
    /// Gets or sets the path of the file in its theme or module, such as <c>Views/Content-Article.liquid</c>.
    /// </summary>
    public string RelativePath { get; set; }

    /// <summary>
    /// Gets or sets the hash of the file when the template was started from it.
    /// </summary>
    public string Hash { get; set; }
}
