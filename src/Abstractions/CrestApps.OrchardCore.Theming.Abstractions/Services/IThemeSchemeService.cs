using CrestApps.OrchardCore.Theming.Models;

namespace CrestApps.OrchardCore.Theming.Services;

/// <summary>
/// The color schemes of the site's front-end theme, and the one the current visitor sees. A theme sets
/// <see cref="ThemingConstants.SchemeAttribute"/> on its <c>html</c> element to the current scheme's id and links
/// <see cref="GetStylesheetUrlAsync"/>.
/// </summary>
public interface IThemeSchemeService
{
    /// <summary>
    /// Gets the name of the cookie that keeps the scheme a visitor picked.
    /// </summary>
    string CookieName { get; }

    /// <summary>
    /// Lists the schemes in the order of the picker. There is always at least one.
    /// </summary>
    /// <returns>The schemes.</returns>
    Task<IReadOnlyList<ThemeScheme>> ListAsync();

    /// <summary>
    /// Gets the scheme pages use until a visitor picks another one.
    /// </summary>
    /// <returns>The site's default scheme.</returns>
    Task<ThemeScheme> GetDefaultAsync();

    /// <summary>
    /// Gets the scheme the current visitor picked, or the site's default one. When the site has a single scheme there is
    /// nothing to pick, so it is always that one.
    /// </summary>
    /// <returns>The scheme of the current page.</returns>
    Task<ThemeScheme> GetCurrentAsync();

    /// <summary>
    /// Gets the application-relative address of the stylesheet of every scheme. It carries the stylesheet's version, so
    /// browsers keep it until a scheme changes.
    /// </summary>
    /// <returns>The address, which starts with <c>~/</c>.</returns>
    Task<string> GetStylesheetUrlAsync();
}
