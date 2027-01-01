using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page that adds a profile from a starter design, or applies one to a profile.
/// </summary>
public class ThemeStarterDesignViewModel
{
    /// <summary>
    /// Gets or sets the name of the new profile. A profile that exists keeps its name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the values of the design's parameters, by name.
    /// </summary>
    public Dictionary<string, string> Values { get; set; } = [];

    /// <summary>
    /// Gets or sets the sections of the home page. One without a content type is left out.
    /// </summary>
    public List<ThemeStarterDesignSection> Sections { get; set; } = [];

    /// <summary>
    /// Gets or sets whether what is in the way is replaced or kept, or <see langword="null"/> when nobody said.
    /// </summary>
    public bool? ReplaceExisting { get; set; }

    /// <summary>
    /// Gets or sets whether the site's own templates for one content type or menu are kept or the design takes their place, or
    /// <see langword="null"/> when nobody said.
    /// </summary>
    public bool? KeepSiteTemplates { get; set; }

    [BindNever]
    public ThemeStarterDesign Design { get; set; }

    /// <summary>
    /// Gets or sets the profile the design is applied to, or <see langword="null"/> for a new one.
    /// </summary>
    [BindNever]
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets whether the profile has this design already, so its values are changed.
    /// </summary>
    [BindNever]
    public bool IsApplied { get; set; }

    /// <summary>
    /// Gets or sets the content types a section can show, by name.
    /// </summary>
    [BindNever]
    public IReadOnlyDictionary<string, string> SectionTypes { get; set; }

    /// <summary>
    /// Gets or sets what each font looks like, by name.
    /// </summary>
    [BindNever]
    public IReadOnlyDictionary<string, string> Fonts { get; set; }

    /// <summary>
    /// Gets or sets the items of the profile the design has too, and that it didn't make or someone changed since.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> InTheWay { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the site's own templates for one content type or menu that the design would take the place of.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> SiteTemplates { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the site's own templates the design always takes the place of.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> ReplacedSiteTemplates { get; set; } = [];

    /// <summary>
    /// Gets or sets what is wrong with single values.
    /// </summary>
    [BindNever]
    public IReadOnlyList<ThemeStarterDesignError> ValueErrors { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a picture can be chosen from the media library here.
    /// </summary>
    [BindNever]
    public bool CanChoosePictures { get; set; }

    [BindNever]
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets what is wrong with the value of a parameter.
    /// </summary>
    /// <param name="name">The name of the parameter.</param>
    public IReadOnlyList<string> GetErrors(string name)
        => ValueErrors.Where(error => string.Equals(error.Parameter, name, StringComparison.OrdinalIgnoreCase)).Select(error => error.Message).ToArray();

    /// <summary>
    /// Gets what is wrong with a section.
    /// </summary>
    /// <param name="section">The section.</param>
    public IReadOnlyList<string> GetErrors(ThemeStarterDesignSection section)
        => string.IsNullOrEmpty(section.ContentType)
            ? []
            : ValueErrors.Where(error => string.Equals(error.SectionContentType, section.ContentType, StringComparison.OrdinalIgnoreCase)).Select(error => error.Message).ToArray();
}
