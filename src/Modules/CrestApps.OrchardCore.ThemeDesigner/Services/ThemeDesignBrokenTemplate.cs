namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A template that asks for a stylesheet or script nothing defines, so every page that uses it fails.
/// </summary>
/// <param name="Template">The template.</param>
/// <param name="Tag">The tag that asks for it.</param>
internal sealed record ThemeDesignBrokenTemplate(ThemeDesignSnapshot Template, ThemeResourceTag Tag)
{
    /// <summary>
    /// Gets whether <paramref name="other"/> is the same template asking for the same resource.
    /// </summary>
    public bool IsSameAs(ThemeDesignBrokenTemplate other)
        => string.Equals(Template.Key, other.Template.Key, StringComparison.OrdinalIgnoreCase) && Tag.IsSameResource(other.Tag);
}
