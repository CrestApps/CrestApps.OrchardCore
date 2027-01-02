using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The template files of the themes and modules, to read and to start a template from. Every method checks that the user
/// may change templates of that side of the site.
/// </summary>
public interface IThemeFileTemplates
{
    /// <summary>
    /// Lists the themes and modules that have template files, the active theme first.
    /// </summary>
    /// <param name="scope">Whether it is for front-end or admin templates.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeFileTemplatePlace>> ListPlacesAsync(ThemeDesignScope scope, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the template files of a theme or module.
    /// </summary>
    /// <param name="profileId">The identifier of the profile whose templates are compared with the files.</param>
    /// <param name="scope">Whether it is for front-end or admin templates.</param>
    /// <param name="place">The value of the place to list.</param>
    /// <param name="search">Text the shape or the path of the file must contain, or <see langword="null"/> for all.</param>
    /// <param name="show">Which files to list.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeFileTemplate>> ListAsync(string profileId, ThemeDesignScope scope, string place, string search = null, ThemeFileTemplateShow show = ThemeFileTemplateShow.All, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a page of what <see cref="ListAsync"/> lists.
    /// </summary>
    /// <param name="profileId">The identifier of the profile whose templates are compared with the files.</param>
    /// <param name="scope">Whether it is for front-end or admin templates.</param>
    /// <param name="place">The value of the place to list.</param>
    /// <param name="search">Text the shape or the path of the file must contain, or <see langword="null"/> for all.</param>
    /// <param name="show">Which files to list.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return at most.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeListPage<ThemeFileTemplate>> ListPageAsync(string profileId, ThemeDesignScope scope, string place, string search, ThemeFileTemplateShow show, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a template file with its source, or <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="profileId">The identifier of the profile whose templates are compared with the files.</param>
    /// <param name="scope">Whether it is for a front-end or an admin template.</param>
    /// <param name="place">The value of the place the file is listed in.</param>
    /// <param name="name">The shape the file renders.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeFileTemplate> FindAsync(string profileId, ThemeDesignScope scope, string place, string name, CancellationToken cancellationToken = default);
}
