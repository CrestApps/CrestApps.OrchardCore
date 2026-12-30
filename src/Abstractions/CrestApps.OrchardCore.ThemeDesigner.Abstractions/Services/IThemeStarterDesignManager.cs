using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Lists the starter designs and makes the items of a profile from one. Visitors see nothing of it until the profile is
/// published, and each item keeps its history.
/// </summary>
public interface IThemeStarterDesignManager
{
    /// <summary>
    /// Lists the designs.
    /// </summary>
    Task<IReadOnlyList<ThemeStarterDesign>> ListAsync();

    /// <summary>
    /// Gets whether the user may add everything a design consists of: templates and stylesheets.
    /// </summary>
    /// <returns>Whether the user can apply a design.</returns>
    Task<bool> CanApplyAsync();

    /// <summary>
    /// Gets a design, or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The name of the design.</param>
    Task<ThemeStarterDesign> FindAsync(string name);

    /// <summary>
    /// Lists the fonts a parameter for a font takes: the name of each, and what it looks like.
    /// </summary>
    IReadOnlyDictionary<string, string> ListFonts();

    /// <summary>
    /// Lists the content types a section of the home page can show, by name, with what each is called.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ListSectionTypesAsync();

    /// <summary>
    /// Lists prices of the site's items that are only a number, drafts included. A design shows the sign it is given before them.
    /// </summary>
    Task<IReadOnlyList<ThemeStarterDesignPrice>> ListPricesAsync();

    /// <summary>
    /// Works out what applying a design would do, and changes nothing.
    /// </summary>
    /// <param name="request">The design, the profile and the values.</param>
    Task<ThemeStarterDesignPlan> PlanAsync(ThemeStarterDesignRequest request);

    /// <summary>
    /// Applies a design to a profile, or to one it adds. It is all or nothing.
    /// </summary>
    /// <param name="request">The design, the profile and the values.</param>
    /// <returns>The outcome, with the identifier of the profile, and what was done.</returns>
    Task<(ThemeDesignResult Result, ThemeStarterDesignPlan Plan)> ApplyAsync(ThemeStarterDesignRequest request);
}
