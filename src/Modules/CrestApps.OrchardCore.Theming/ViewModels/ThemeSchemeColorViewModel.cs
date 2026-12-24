using Microsoft.AspNetCore.Mvc.Localization;

namespace CrestApps.OrchardCore.Theming.ViewModels;

/// <summary>
/// A color field of the scheme editor: a native color picker and the color as text, kept in step.
/// </summary>
public class ThemeSchemeColorViewModel
{
    /// <summary>
    /// Gets or sets the name of the property, without the editor's prefix.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the color.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets whether the color must be given.
    /// </summary>
    public bool IsRequired { get; set; }

    /// <summary>
    /// Gets or sets the label.
    /// </summary>
    public LocalizedHtmlString Label { get; set; }

    /// <summary>
    /// Gets or sets the hint.
    /// </summary>
    public LocalizedHtmlString Hint { get; set; }
}
