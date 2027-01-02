namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// A field of a content type.
/// </summary>
/// <param name="Part">The name the part has on the type.</param>
/// <param name="Name">The name of the field.</param>
/// <param name="Type">The type of the field, such as <c>NumericField</c>.</param>
/// <param name="Label">What the field is called.</param>
/// <param name="Scale">How many decimals a number has.</param>
internal sealed record ContentCardField(string Part, string Name, string Type, string Label, int Scale)
{
    /// <summary>
    /// Gets the name of the shape that shows it.
    /// </summary>
    public string Shape => $"{Part}-{Name}";
}
