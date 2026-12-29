using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The template files of the themes and modules, to read and to start a template from. Every method checks that the user
/// may change templates of the kind.
/// </summary>
public interface IThemeFileTemplates
{
    /// <summary>
    /// Lists the themes and modules that have template files, the active theme first.
    /// </summary>
    /// <param name="kind">Whether it is for front-end or admin templates.</param>
    Task<IReadOnlyList<ThemeFileTemplatePlace>> ListPlacesAsync(ThemeDesignChangeKind kind);

    /// <summary>
    /// Lists the template files of a theme or module.
    /// </summary>
    /// <param name="kind">Whether it is for front-end or admin templates.</param>
    /// <param name="place">The value of the place to list.</param>
    /// <param name="search">Text the shape or the path of the file must contain, or <see langword="null"/> for all.</param>
    /// <param name="show">Which files to list.</param>
    Task<IReadOnlyList<ThemeFileTemplate>> ListAsync(ThemeDesignChangeKind kind, string place, string search = null, ThemeFileTemplateShow show = ThemeFileTemplateShow.All);

    /// <summary>
    /// Gets a template file with its source, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="kind">Whether it is for a front-end or an admin template.</param>
    /// <param name="place">The value of the place the file is listed in.</param>
    /// <param name="name">The shape the file renders.</param>
    Task<ThemeFileTemplate> FindAsync(ThemeDesignChangeKind kind, string place, string name);
}
