namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What is wrong with a value a starter design is applied with.
/// </summary>
public sealed class ThemeStarterDesignError
{
    /// <summary>
    /// Gets or sets what is wrong, for a person to read.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets the name of the parameter the value is for, or <see langword="null"/> when it is no parameter's.
    /// </summary>
    public string Parameter { get; set; }

    /// <summary>
    /// Gets or sets the content type of the section of the home page it is about, or <see langword="null"/> when it is about none.
    /// </summary>
    public string SectionContentType { get; set; }
}
