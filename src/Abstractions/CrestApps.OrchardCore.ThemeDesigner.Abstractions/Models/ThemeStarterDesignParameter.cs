namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// One thing a person or the AI can change about a starter design when it is applied.
/// </summary>
public sealed class ThemeStarterDesignParameter
{
    /// <summary>
    /// Gets or sets the name the design's files use, such as <c>accent</c> for <c>[[accent]]</c>.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what it is called in the admin.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets what it is for.
    /// </summary>
    public string Hint { get; set; }

    /// <summary>
    /// Gets or sets the heading it is listed under in the admin.
    /// </summary>
    public string Group { get; set; }

    /// <summary>
    /// Gets or sets what it takes.
    /// </summary>
    public ThemeStarterDesignParameterType Type { get; set; }

    /// <summary>
    /// Gets or sets what it is when nobody gives a value.
    /// </summary>
    public string Default { get; set; }

    /// <summary>
    /// Gets or sets whether the AI has to say what the person gave for it, even when that is nothing. For facts a visitor looks
    /// for, such as the address: a design without them looks finished, and nobody notices.
    /// </summary>
    public bool MustBeAnswered { get; set; }

    /// <summary>
    /// Gets or sets the names of the colors this color is read on. It is made darker or lighter until it stands out
    /// enough from each of them.
    /// </summary>
    public List<string> ReadOn { get; set; } = [];
}
