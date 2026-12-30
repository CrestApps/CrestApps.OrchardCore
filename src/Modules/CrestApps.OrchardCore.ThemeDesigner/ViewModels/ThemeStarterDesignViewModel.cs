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

    [BindNever]
    public ThemeStarterDesign Design { get; set; }

    /// <summary>
    /// Gets or sets the profile the design is applied to, or <see langword="null"/> for a new one.
    /// </summary>
    [BindNever]
    public ThemeProfileSummary Profile { get; set; }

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

    [BindNever]
    public IShape Editor { get; set; }
}
