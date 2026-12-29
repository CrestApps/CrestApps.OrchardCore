using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A template that asks for a stylesheet or script nothing defines, so every page that uses it fails.
/// </summary>
/// <param name="Template">The template.</param>
/// <param name="Tag">The tag that asks for it.</param>
internal sealed record ThemeDesignBrokenTemplate(ThemeProfileItem Template, ThemeResourceTag Tag)
{
    /// <summary>
    /// Gets what identifies the template on the site.
    /// </summary>
    public string Key => ThemeProfileContent.GetKey(Template.Kind, Template.Name);

    /// <summary>
    /// Gets whether <paramref name="other"/> is the same template asking for the same resource.
    /// </summary>
    public bool IsSameAs(ThemeDesignBrokenTemplate other)
        => string.Equals(Key, other.Key, StringComparison.OrdinalIgnoreCase) && Tag.IsSameResource(other.Tag);
}
